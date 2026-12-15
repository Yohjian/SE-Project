using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using QuattroLingo.Exceptions;

namespace QuattroLingo.Extensions
{
    public static class ClaimsPrincipalExtensions
    {
        extension(ClaimsPrincipal user)
        {
            public string GetUserId() =>
                user.FindFirstValue(JwtRegisteredClaimNames.Sub)
                ?? throw new UnauthorizedException("User id is missing from the token.");
        }
    }
}
