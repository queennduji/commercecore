using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Security.Claims;
using OrderService.Infrastructure.Options;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace OrderService.Infrastructure.Clients;

/// <summary>
/// Authenticates calls this service makes on its own behalf. A Kafka consumer has no inbound
/// request, so ForwardAuthorizationHandler has no caller token to copy: committing stock after
/// shipment.dispatched.v1 went out with no Authorization header, InventoryService answered 401,
/// and orders never left Paid.
///
/// Only acts when there is no HTTP request at all. During a request the caller's own token (or its
/// absence) is left exactly as it is, so this can never raise what a shopper is allowed to do.
/// The token carries no role and lives for a couple of minutes.
/// </summary>
public class ServiceAuthorizationHandler : DelegatingHandler
{
    public const string Subject = "order-service";

    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ServiceTokenOptions _options;

    public ServiceAuthorizationHandler(IHttpContextAccessor httpContextAccessor, IOptions<ServiceTokenOptions> options)
    {
        _httpContextAccessor = httpContextAccessor;
        _options = options.Value;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (_httpContextAccessor.HttpContext is null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken());
        }

        return base.SendAsync(request, cancellationToken);
    }

    private string CreateToken()
    {
        var key = new SymmetricSecurityKey(Convert.FromBase64String(_options.Key));
        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: [new Claim(JwtRegisteredClaimNames.Sub, Subject)],
            expires: DateTime.UtcNow.Add(Lifetime),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
