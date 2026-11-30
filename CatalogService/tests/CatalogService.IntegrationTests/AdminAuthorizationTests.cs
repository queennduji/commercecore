using System.Net;
using System.Net.Http.Headers;
using CatalogService.IntegrationTests.Fixtures;

namespace CatalogService.IntegrationTests;

[Collection("CatalogApi")]
public class AdminAuthorizationTests
{
    private readonly HttpClient _nonAdminClient;

    public AdminAuthorizationTests(CatalogApiFixture fixture)
    {
        _nonAdminClient = fixture.Factory.CreateClient();
        _nonAdminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokenFactory.CreateAccessToken());
    }

    // No request bodies or real ids needed: authorization rejects the call before either is read.
    [Theory]
    [InlineData("POST", "/api/categories")]
    [InlineData("PUT", "/api/categories/{id}")]
    [InlineData("DELETE", "/api/categories/{id}")]
    [InlineData("POST", "/api/products")]
    [InlineData("PUT", "/api/products/{id}")]
    [InlineData("DELETE", "/api/products/{id}")]
    [InlineData("POST", "/api/products/{id}/images/upload-url")]
    [InlineData("POST", "/api/products/{id}/images")]
    [InlineData("DELETE", "/api/products/{id}/images/{id}")]
    public async Task AdminEndpoint_WithNonAdminToken_ReturnsForbidden(string method, string path)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path.Replace("{id}", Guid.NewGuid().ToString()));

        var response = await _nonAdminClient.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
