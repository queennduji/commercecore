using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Claims;
using OrderService.Application.Interfaces;
using OrderService.Infrastructure;
using OrderService.Infrastructure.Clients;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace OrderService.UnitTests.Clients;

/// <summary>What Authorization header actually leaves for InventoryService, using the real client
/// registration - a handler that exists but isn't wired into the pipeline would be no fix.</summary>
public class InventoryAuthorizationTests
{
    private static readonly string Key = Convert.ToBase64String(Enumerable.Range(0, 32).Select(i => (byte)i).ToArray());
    private const string Issuer = "tests-issuer";
    private const string Audience = "tests-audience";

    private static async Task<string?> CommitAndCaptureAuthorizationAsync(HttpContext? httpContext)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = Key,
            ["Jwt:Issuer"] = Issuer,
            ["Jwt:Audience"] = Audience,
            ["InventoryService:BaseUrl"] = "http://inventory.test"
        }).Build();
        var capture = new CapturingHandler();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure(configuration);
        services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = httpContext });
        services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(() => capture));

        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IInventoryServiceClient>().CommitAsync(Guid.NewGuid());

        return capture.Authorization;
    }

    [Fact]
    public async Task OutsideARequest_SendsAShortLivedRolelessTokenInventoryAccepts()
    {
        var authorization = await CommitAndCaptureAuthorizationAsync(httpContext: null);

        Assert.StartsWith("Bearer ", authorization);
        // The same checks InventoryService's Program.cs applies to inbound tokens.
        var principal = new JwtSecurityTokenHandler().ValidateToken(authorization!["Bearer ".Length..],
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                ValidIssuer = Issuer,
                ValidAudience = Audience,
                IssuerSigningKey = new SymmetricSecurityKey(Convert.FromBase64String(Key))
            }, out var token);

        Assert.Empty(principal.FindAll(ClaimTypes.Role));
        Assert.Equal(ServiceAuthorizationHandler.Subject, ((JwtSecurityToken)token).Subject);
        Assert.True(token.ValidTo <= DateTime.UtcNow.AddMinutes(3));
    }

    [Fact]
    public async Task DuringARequest_ForwardsTheCallersOwnToken()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Authorization = "Bearer callers-token";

        Assert.Equal("Bearer callers-token", await CommitAndCaptureAuthorizationAsync(context));
    }

    [Fact]
    public async Task DuringAnAnonymousRequest_AddsNoToken()
    {
        Assert.Null(await CommitAndCaptureAuthorizationAsync(new DefaultHttpContext()));
    }

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public string? Authorization { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Authorization = request.Headers.Authorization?.ToString();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
