using System.Net;
using System.Net.Http.Headers;
using InventoryService.IntegrationTests.Fixtures;

namespace InventoryService.IntegrationTests;

[Collection("InventoryApi")]
public class AdminAuthorizationTests
{
    private readonly HttpClient _nonAdminClient;

    public AdminAuthorizationTests(InventoryApiFixture fixture)
    {
        _nonAdminClient = fixture.Factory.CreateClient();
        _nonAdminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokenFactory.CreateAccessToken());
    }

    // No request bodies or real ids needed: authorization rejects the call before either is read.
    [Theory]
    [InlineData("POST", "/api/inventory/adjust")]
    [InlineData("POST", "/api/locations")]
    [InlineData("PUT", "/api/locations/{id}")]
    [InlineData("DELETE", "/api/locations/{id}")]
    public async Task AdminEndpoint_WithNonAdminToken_ReturnsForbidden(string method, string path)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path.Replace("{id}", Guid.NewGuid().ToString()));

        var response = await _nonAdminClient.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
