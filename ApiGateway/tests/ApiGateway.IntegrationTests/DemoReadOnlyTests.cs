using System.Net;
using System.Net.Http.Headers;
using ApiGateway.IntegrationTests.Fixtures;

namespace ApiGateway.IntegrationTests;

[Collection("ApiGateway")]
public class DemoReadOnlyTests
{
    private const string Id = "00000000-0000-0000-0000-000000000001";

    private readonly ApiGatewayFixture _fixture;

    public DemoReadOnlyTests(ApiGatewayFixture fixture)
    {
        _fixture = fixture;
        _fixture.Backend.ReceivedRequests.Clear();
    }

    private HttpClient ClientWithRole(string? role)
    {
        var client = _fixture.Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", TestTokenFactory.CreateAccessToken(role: role));
        return client;
    }

    [Theory]
    [InlineData("POST", "/api/orders/checkout")]
    [InlineData("POST", $"/api/orders/{Id}/pay")]
    [InlineData("POST", $"/api/orders/{Id}/cancel")]
    [InlineData("POST", $"/api/carts/{Id}/items")]
    [InlineData("PUT", $"/api/carts/{Id}/items/{Id}")]
    [InlineData("DELETE", $"/api/carts/{Id}")]
    [InlineData("POST", "/api/carts/me/merge")]
    [InlineData("POST", "/api/payments/charge")]
    [InlineData("POST", "/api/inventory/reservations")]
    [InlineData("PATCH", $"/api/products/{Id}")]
    public async Task DemoToken_Write_IsForbiddenAndNeverReachesBackend(string method, string path)
    {
        var response = await ClientWithRole("Demo").SendAsync(new HttpRequestMessage(new HttpMethod(method), path));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("read-only demo", await response.Content.ReadAsStringAsync());
        Assert.Empty(_fixture.Backend.ReceivedRequests);
    }

    [Theory]
    [InlineData("/api/orders/me")]
    [InlineData("/api/carts/me")]
    [InlineData($"/api/shipments/order/{Id}")]
    [InlineData("/api/products")]
    public async Task DemoToken_Read_ProxiesThrough(string path)
    {
        var response = await ClientWithRole("Demo").GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Single(_fixture.Backend.ReceivedRequests);
    }

    [Theory]
    [InlineData("/api/auth/refresh")]
    [InlineData("/api/auth/revoke")]
    public async Task DemoToken_AuthEndpoints_StillWork(string path)
    {
        var response = await ClientWithRole("Demo").PostAsync(path, content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Single(_fixture.Backend.ReceivedRequests);
    }

    [Fact]
    public async Task OrdinaryToken_Write_ProxiesThrough()
    {
        var response = await ClientWithRole(role: null).PostAsync("/api/orders/checkout", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Single(_fixture.Backend.ReceivedRequests);
    }
}
