using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using QuattroLingo.BackgroundServices;
using QuattroLingo.Data;
using QuattroLingo.Entities;
using QuattroLingo.Helpers;
using QuattroLingo.Hubs;
using QuattroLingo.Interfaces.Repositories;
using QuattroLingo.Interfaces.Services;
using QuattroLingo.Middleware;
using QuattroLingo.Repositories;
using QuattroLingo.Services;
using Scalar.AspNetCore;

DotNetEnv.Env.Load("../.env");
var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = Limits.MaxRequestBodyBytes);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(
            builder.Configuration.GetConnectionString("DefaultConnection"),
            npgsql => npgsql.ConfigureDataSource(dataSource =>
                dataSource.Name = "quattrolingo-db")));
builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>(tags: ["ready"]);

var telemetry = builder.Services.AddOpenTelemetry()
    .WithMetrics(metrics => metrics
        .AddAspNetCoreInstrumentation()
        .AddMeter("System.Runtime")
        .AddMeter("Npgsql")
        .AddMeter(GameMetrics.MeterName));

if (builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"] is not null)
{
    telemetry.UseOtlpExporter();
}

builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.Password.RequireDigit = true;
    options.Password.RequiredLength = 8;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequireUppercase = false;
})
.AddEntityFrameworkStores<AppDbContext>()
.AddDefaultTokenProviders();

var jwtSection = builder.Configuration.GetSection("Jwt");
var jwtKey = jwtSection["Key"]
    ?? throw new InvalidOperationException("JWT Key is not configured.");

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.MapInboundClaims = false;

    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = jwtSection["Issuer"],
        ValidAudience = jwtSection["Audience"],
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
        RoleClaimType = TokenService.RoleClaimType,
    };

    options.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            var accessToken = context.Request.Query["access_token"];

            // Only for hub URLs; tokens in query strings can end up in access logs.
            if (!string.IsNullOrEmpty(accessToken) &&
                context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
            {
                context.Token = accessToken;
            }

            return Task.CompletedTask;
        }
    };
});

builder.Services.AddAuthorization();

var allowedOrigins = builder.Configuration
    .GetSection("AllowedOrigins")
    .Get<string[]>() ?? [];

builder.Services.AddCors(options =>
{
    options.AddPolicy("DevPolicy", policy =>
        policy.WithOrigins(allowedOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials()
              .WithExposedHeaders("Content-Disposition"));
});

builder.Services.Configure<RateLimitOptions>(
    builder.Configuration.GetSection(RateLimitOptions.SectionName));

// Behind nginx/Caddy the socket address is the proxy's, so trust X-Forwarded-For
// only from the configured proxies (plus loopback, which is trusted by default).
builder.Services.AddOptions<ForwardedHeadersOptions>()
    .Configure<IOptions<RateLimitOptions>>((o, limits) =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        o.ForwardLimit = 1;
        // Entries are single addresses ("172.18.0.3") or subnets ("172.18.0.0/16").
        foreach (var entry in limits.Value.TrustedProxies)
        {
            if (entry.Contains('/'))
                o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(entry));
            else
                o.KnownProxies.Add(IPAddress.Parse(entry));
        }
    });

static string ClientIp(HttpContext ctx) =>
    ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";

// Limits are read per request so configuration (and tests) can change them.
static RateLimitOptions RateLimitsFor(HttpContext ctx) =>
    ctx.RequestServices.GetRequiredService<IOptions<RateLimitOptions>>().Value;

static RateLimitPartition<string> PerIp(HttpContext ctx, Func<RateLimitOptions, int> perMinute)
{
    var limits = RateLimitsFor(ctx);
    return limits.Enabled
        ? RateLimitPartition.GetFixedWindowLimiter(ClientIp(ctx), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = perMinute(limits),
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        })
        : RateLimitPartition.GetNoLimiter("disabled");
}

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, token) =>
    {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
            context.HttpContext.Response.Headers.RetryAfter =
                ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();

        await context.HttpContext.Response.WriteAsJsonAsync(new
        {
            status = 429,
            title = "Too Many Requests",
            detail = "Too many requests. Please wait a moment and try again."
        }, options: null, contentType: "application/problem+json", cancellationToken: token);
    };

    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
    {
        var limits = RateLimitsFor(ctx);
        if (!limits.Enabled)
            return RateLimitPartition.GetNoLimiter("disabled");

        var key = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value is { } sub
            ? $"user:{sub}"
            : $"ip:{ClientIp(ctx)}";

        return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = limits.GlobalPerMinute,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        });
    });

    options.AddPolicy("auth", ctx => PerIp(ctx, l => l.AuthPerMinute));
    options.AddPolicy("room-lookup", ctx => PerIp(ctx, l => l.RoomLookupPerMinute));
    options.AddPolicy("hub-connect", ctx => PerIp(ctx, l => l.HubConnectPerMinute));
});

builder.Services.AddControllers()
    .ConfigureApiBehaviorOptions(o =>
    {
        // Keeps the usual validation problem shape, but replaces the raw
        // System.Text.Json messages (e.g. a number too big for an int) with a readable one.
        o.InvalidModelStateResponseFactory = context =>
        {
            const string conversionError = "could not be converted";
            var hasConversionError = context.ModelState.Values
                .SelectMany(v => v.Errors)
                .Any(e => e.ErrorMessage.Contains(conversionError));

            var errors = new Dictionary<string, string[]>();
            foreach (var (key, entry) in context.ModelState)
            {
                if (entry.Errors.Count == 0)
                    continue;

                // "The request field is required." is only noise next to a JSON conversion error.
                if (hasConversionError && key == "request")
                    continue;

                errors[key] = entry.Errors
                    .Select(e => e.ErrorMessage.Contains(conversionError)
                        ? $"'{key.TrimStart('$', '.')}' has an invalid value. Use a whole number within the allowed range."
                        : e.ErrorMessage)
                    .ToArray();
            }

            var problem = new ValidationProblemDetails(errors)
            {
                Status = StatusCodes.Status400BadRequest,
                Detail = errors.Values.SelectMany(m => m).FirstOrDefault()
            };

            return new BadRequestObjectResult(problem)
            {
                ContentTypes = { "application/problem+json" }
            };
        };
    });
builder.Services.AddOpenApi();

builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<ITokenService, TokenService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<ISetRepository, SetRepository>();
builder.Services.AddScoped<ISetService, SetService>();
builder.Services.AddScoped<IRoomRepository, RoomRepository>();
builder.Services.AddScoped<IQuizRepository, QuizRepository>();
builder.Services.AddScoped<IQuizService, QuizService>();
builder.Services.AddScoped<IPracticeService, PracticeService>();
builder.Services.AddScoped<IRoomService, RoomService>();

builder.Services.AddSignalR(options => options.AddFilter<ExceptionHubFilter>());

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(new GameOptions());
builder.Services.AddSingleton<IGameNotifier, SignalRGameNotifier>();
builder.Services.AddSingleton<IGameService, GameService>();
builder.Services.AddHostedService<RoomCleanupService>();

var app = builder.Build();

app.UseForwardedHeaders();

app.UseMiddleware<ExceptionHandlingMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseCors("DevPolicy");
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.MapControllers();
app.MapHub<GameHub>("/hubs/game").RequireRateLimiting("hub-connect");

app.MapHealthChecks("/health/live", new()
{
    Predicate = _ => false
})
.DisableRateLimiting();

app.MapHealthChecks("/health/ready", new()
{
    Predicate = check => check.Tags.Contains("ready")
})
.DisableRateLimiting();

// Auto-apply migrations on startup
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (db.Database.IsRelational())
    {
        db.Database.Migrate();
        await PracticeDataSeeder.SeedAsync(db);
    }
}

// Live games die with the process: anything left InProgress can never finish.
await app.Services.GetRequiredService<IGameService>().ReconcileOnStartupAsync();

app.Run();

public partial class Program { }
