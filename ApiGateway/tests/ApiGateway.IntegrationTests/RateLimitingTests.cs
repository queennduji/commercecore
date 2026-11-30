using System.Net;
using ApiGateway.IntegrationTests.Fixtures;

namespace ApiGateway.IntegrationTests;

/// <summary>A fresh <see cref="RateLimitedApiGatewayFixture"/> per test (own
/// WebApplicationFactory, own rate-limiter state, tiny limits) – sharing limiter state would make
/// each test depend on how many requests the others happened to send first.</summary>
public class RateLimitingTests : IAsyncLifetime
{
    private const string General = "/api/carts/00000000-0000-0000-0000-000000000001";
    private const string Catalog = "/api/products";

    private readonly RateLimitedApiGatewayFixture _fixture = new();
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        _client = _fixture.Factory.CreateClient();
    }

    public Task DisposeAsync() => _fixture.DisposeAsync();

    private async Task<HttpStatusCode> SendAsync(HttpMethod method, string path) =>
        (await _client.SendAsync(new HttpRequestMessage(method, path))).StatusCode;

    private async Task ExhaustAsync(string path, int permits)
    {
        for (var i = 0; i < permits; i++)
        {
            Assert.Equal(HttpStatusCode.OK, await SendAsync(HttpMethod.Get, path));
        }
    }

    [Fact]
    public async Task RequestsWithinLimit_Succeed_ThenExceedingRequest_Returns429WithRetryAfter()
    {
        await ExhaustAsync(General, RateLimitedApiGatewayFixture.PermitLimit);

        var rejected = await _client.GetAsync(General);

        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.True(rejected.Headers.Contains("Retry-After"), "Expected a Retry-After header on the 429 response.");
    }

    [Theory]
    [InlineData("/api/products")]
    [InlineData("/api/categories")]
    [InlineData("/api/inventory/00000000-0000-0000-0000-000000000001")]
    public async Task CatalogReads_GetTheLargerLimit_ThenAreLimitedToo(string path)
    {
        await ExhaustAsync(path, RateLimitedApiGatewayFixture.CatalogReadPermitLimit);

        Assert.Equal(HttpStatusCode.TooManyRequests, await SendAsync(HttpMethod.Get, path));
    }

    [Fact]
    public async Task CatalogReads_DoNotSpendTheGeneralBudget()
    {
        await ExhaustAsync(Catalog, RateLimitedApiGatewayFixture.CatalogReadPermitLimit);

        await ExhaustAsync(General, RateLimitedApiGatewayFixture.PermitLimit);
    }

    [Theory]
    [InlineData("POST", "/api/products")]
    [InlineData("POST", "/api/inventory/adjust")]
    [InlineData("GET", "/api/inventory/reservations/00000000-0000-0000-0000-000000000001")]
    [InlineData("POST", "/api/auth/login")]
    [InlineData("GET", "/api/productsX")]
    public async Task EverythingElse_StaysOnTheGeneralLimit(string method, string path)
    {
        await ExhaustAsync(General, RateLimitedApiGatewayFixture.PermitLimit);

        Assert.Equal(HttpStatusCode.TooManyRequests, await SendAsync(new HttpMethod(method), path));
    }
}
