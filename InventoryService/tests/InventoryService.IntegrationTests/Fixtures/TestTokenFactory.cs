using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.IdentityModel.Tokens;

namespace InventoryService.IntegrationTests.Fixtures;

public static class TestTokenFactory
{
    public static string CreateAdminAccessToken() => CreateAccessToken(role: "Admin");

    // What OrderService sends: its ServiceAuthorizationHandler signs a token with this role.
    public static string CreateServiceAccessToken() => CreateAccessToken(role: "Service");

    public static string CreateAccessToken(string? role = null)
    {
        var key = new SymmetricSecurityKey(Convert.FromBase64String(InventoryApiFixture.JwtKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, Guid.NewGuid().ToString()),
            new(JwtRegisteredClaimNames.Email, "test-user@example.com")
        };

        // ClaimTypes.Role matches what AuthenticationService's TokenService issues.
        if (role is not null)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        var token = new JwtSecurityToken(
            issuer: InventoryApiFixture.JwtIssuer,
            audience: InventoryApiFixture.JwtAudience,
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(15),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
