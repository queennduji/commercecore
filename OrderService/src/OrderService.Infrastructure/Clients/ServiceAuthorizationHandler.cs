using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Security.Claims;
using OrderService.Infrastructure.Options;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace OrderService.Infrastructure.Clients;

/// <summary>
/// Authenticates this service's calls to InventoryService as itself, not as whichever shopper
/// happens to be checking out. Reserving, releasing and committing stock are steps of an order's
/// lifecycle that OrderService drives, so InventoryService only accepts them from a caller holding
/// the Service role (or an admin) - a shopper's own token no longer works there.
///
/// Used for every call, in or out of a request. A Kafka consumer has no inbound request to copy a
/// token from (committing stock after shipment.dispatched.v1 once went out with no Authorization
/// header, InventoryService answered 401, and orders never left Paid), and a request that does have
/// one must not pass it on, since that is exactly the token that must not be enough.
/// The token lives for a couple of minutes.
/// </summary>
public class ServiceAuthorizationHandler : DelegatingHandler
{
    public const string Subject = "order-service";
    public const string Role = "Service";

    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);

    private readonly ServiceTokenOptions _options;

    public ServiceAuthorizationHandler(IOptions<ServiceTokenOptions> options)
    {
        _options = options.Value;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken());

        return base.SendAsync(request, cancellationToken);
    }

    private string CreateToken()
    {
        var key = new SymmetricSecurityKey(Convert.FromBase64String(_options.Key));
        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims:
            [
                new Claim(JwtRegisteredClaimNames.Sub, Subject),
                // ClaimTypes.Role matches what AuthenticationService's TokenService issues.
                new Claim(ClaimTypes.Role, Role)
            ],
            expires: DateTime.UtcNow.Add(Lifetime),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
