using System.Net;
using ApiGateway.IntegrationTests.Fixtures;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ApiGateway.IntegrationTests;

/// <summary>The rate limiter's idea of "one client" behind a reverse proxy. Each test builds its
/// own host so no limiter state leaks between them.</summary>
public class ForwardedClientAddressTests : IAsyncLifetime
{
    private const string PeerHeader = "X-Test-Peer";
    private const string Proxy = "172.20.0.5";
    private const string Stranger = "203.0.113.50";

    private readonly FakeBackendServer _backend = new();

    public Task InitializeAsync() => _backend.StartAsync();

    public async Task DisposeAsync() => await _backend.DisposeAsync();

    private WebApplicationFactory<Program> CreateFactory(string? trustedNetwork) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configBuilder) =>
            {
                var settings = new Dictionary<string, string?>
                {
                    ["Jwt:Key"] = ApiGatewayFixture.JwtKey,
                    ["Jwt:Issuer"] = ApiGatewayFixture.JwtIssuer,
                    ["Jwt:Audience"] = ApiGatewayFixture.JwtAudience,
                    ["Otel:ServiceName"] = "ApiGateway.Tests",
                    ["Otel:TracesEndpoint"] = "http://127.0.0.1:1",
                    ["Otel:LogsEndpoint"] = "http://127.0.0.1:1",
                    ["RateLimiting:PermitLimit"] = "1",
                    ["RateLimiting:WindowSeconds"] = "60",
                    ["ReverseProxy:Clusters:catalog-cluster:Destinations:d1:Address"] = _backend.BaseUrl
                };
                if (trustedNetwork is not null)
                {
                    settings["TrustedProxies:Networks:0"] = trustedNetwork;
                }
                configBuilder.AddInMemoryCollection(settings);
            });
            // TestServer has no socket, so the connecting address has to be supplied.
            builder.ConfigureServices(services => services.AddSingleton<IStartupFilter, FakePeerAddressFilter>());
        });

    private static async Task<HttpStatusCode> GetAsync(HttpClient client, string peer, string forwardedFor)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/products");
        request.Headers.Add(PeerHeader, peer);
        request.Headers.Add("X-Forwarded-For", forwardedFor);
        return (await client.SendAsync(request)).StatusCode;
    }

    [Fact]
    public async Task TrustedProxy_EachForwardedClientGetsItsOwnLimit()
    {
        await using var factory = CreateFactory("172.16.0.0/12");
        var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, Proxy, "198.51.100.1"));
        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, Proxy, "198.51.100.2"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await GetAsync(client, Proxy, "198.51.100.1"));
    }

    [Fact]
    public async Task TrustedProxy_OnlyTheAddressTheProxyAppendedCounts()
    {
        await using var factory = CreateFactory("172.16.0.0/12");
        var client = factory.CreateClient();

        // nginx appends the real address to whatever the caller sent, so a made-up first entry
        // must not buy a new bucket.
        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, Proxy, "10.9.9.1, 198.51.100.1"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await GetAsync(client, Proxy, "10.9.9.2, 198.51.100.1"));
    }

    [Fact]
    public async Task UntrustedPeer_ForwardedHeaderIsIgnored()
    {
        await using var factory = CreateFactory("172.16.0.0/12");
        var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, Stranger, "198.51.100.1"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await GetAsync(client, Stranger, "198.51.100.2"));
    }

    [Fact]
    public async Task NoTrustedNetworks_ForwardedHeaderIsIgnored()
    {
        await using var factory = CreateFactory(trustedNetwork: null);
        var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, Proxy, "198.51.100.1"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await GetAsync(client, Proxy, "198.51.100.2"));
    }

    private sealed class FakePeerAddressFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                if (context.Request.Headers.TryGetValue(PeerHeader, out var peer))
                {
                    context.Connection.RemoteIpAddress = IPAddress.Parse(peer.ToString());
                }
                return nextMiddleware();
            });
            next(app);
        };
    }
}
