using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using QuattroLingo.Exceptions;
using QuattroLingo.Extensions;

namespace QuattroLingo.Tests.Extensions
{
    public class ClaimsPrincipalExtensionsTests
    {
        private static ClaimsPrincipal MakeUser(params Claim[] claims) =>
            new(new ClaimsIdentity(claims, "TestAuth"));

        [Fact]
        public void GetUserId_TokenWithSubClaim_ReturnsIt()
        {
            var user = MakeUser(new Claim(JwtRegisteredClaimNames.Sub, "user-1"));

            Assert.Equal("user-1", user.GetUserId());
        }

        [Fact]
        public void GetUserId_OnlyNameIdentifierClaim_ThrowsUnauthorized()
        {
            var user = MakeUser(new Claim(ClaimTypes.NameIdentifier, "user-1"));

            Assert.Throws<UnauthorizedException>(() => user.GetUserId());
        }

        [Fact]
        public void GetUserId_AnonymousUser_ThrowsUnauthorized()
        {
            Assert.Throws<UnauthorizedException>(() => new ClaimsPrincipal().GetUserId());
        }
    }
}
