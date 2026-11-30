using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.IdentityModel.Tokens;

namespace ShippingService.IntegrationTests.Fixtures;

public static class TestTokenFactory
{
    public static string CreateAdminAccessToken() => CreateAccessToken(role: "Admin");

    public static string CreateAccessToken(Guid? userId = null, string? role = null)
    {
        var key = new SymmetricSecurityKey(Convert.FromBase64String(ShippingApiFixture.JwtKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, (userId ?? Guid.NewGuid()).ToString()),
            new(JwtRegisteredClaimNames.Email, "test-shopper@example.com")
        };

        // ClaimTypes.Role matches what AuthenticationService's TokenService issues.
        if (role is not null)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        var token = new JwtSecurityToken(
            issuer: ShippingApiFixture.JwtIssuer,
            audience: ShippingApiFixture.JwtAudience,
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(15),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
