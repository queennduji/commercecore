using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using InventoryService.Application.Commands;
using InventoryService.Application.Dtos;
using InventoryService.IntegrationTests.Fixtures;

namespace InventoryService.IntegrationTests;

[Collection("InventoryApi")]
public class InventoryEndpointsTests
{
    private readonly HttpClient _client;
    private readonly HttpClient _adminClient;
    // Reserve/release/commit belong to OrderService, which signs in with the Service role.
    private readonly HttpClient _serviceClient;
    // An ordinary signed-in shopper: no role at all.
    private readonly HttpClient _shopperClient;

    public InventoryEndpointsTests(InventoryApiFixture fixture)
    {
        _client = fixture.Factory.CreateClient();

        _adminClient = fixture.Factory.CreateClient();
        _adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokenFactory.CreateAdminAccessToken());

        _serviceClient = fixture.Factory.CreateClient();
        _serviceClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokenFactory.CreateServiceAccessToken());

        _shopperClient = fixture.Factory.CreateClient();
        _shopperClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokenFactory.CreateAccessToken());
    }

    [Fact]
    public async Task Adjust_WithoutAuth_ReturnsUnauthorized()
    {
        var response = await _client.PostAsJsonAsync("/api/inventory/adjust", new AdjustStockCommand(Guid.NewGuid(), Guid.NewGuid(), 5, "restock"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Adjust_NewInventoryRecord_CreatesItWithPositiveOnHand()
    {
        var location = await CreateLocationAsync();
        var productId = Guid.NewGuid();

        var response = await _adminClient.PostAsJsonAsync("/api/inventory/adjust", new AdjustStockCommand(productId, location.Id, 25, "initial stock"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var item = await response.Content.ReadFromJsonAsync<InventoryItemDto>();
        Assert.Equal(25, item!.OnHand);
        Assert.Equal(25, item.Available);
    }

    [Fact]
    public async Task Adjust_NegativeBeyondOnHand_ReturnsBadRequest()
    {
        var location = await CreateLocationAsync();
        var productId = Guid.NewGuid();
        await _adminClient.PostAsJsonAsync("/api/inventory/adjust", new AdjustStockCommand(productId, location.Id, 5, "seed"));

        var response = await _adminClient.PostAsJsonAsync("/api/inventory/adjust", new AdjustStockCommand(productId, location.Id, -10, "over-correction"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ReserveReleaseCommit_FullLifecycle_UpdatesStockCorrectly()
    {
        var location = await CreateLocationAsync();
        var productId = Guid.NewGuid();
        await _adminClient.PostAsJsonAsync("/api/inventory/adjust", new AdjustStockCommand(productId, location.Id, 20, "seed"));

        var reserveResponse = await _serviceClient.PostAsJsonAsync(
            "/api/inventory/reservations",
            new ReserveStockCommand(productId, location.Id, 8, "order-1"));
        Assert.Equal(HttpStatusCode.Created, reserveResponse.StatusCode);
        var reservation = await reserveResponse.Content.ReadFromJsonAsync<StockReservationDto>();

        var afterReserve = await _client.GetAsync($"/api/inventory/{productId}/{location.Id}");
        var itemAfterReserve = await afterReserve.Content.ReadFromJsonAsync<InventoryItemDto>();
        Assert.Equal(20, itemAfterReserve!.OnHand);
        Assert.Equal(8, itemAfterReserve.Reserved);
        Assert.Equal(12, itemAfterReserve.Available);

        var commitResponse = await _serviceClient.PostAsync($"/api/inventory/reservations/{reservation!.Id}/commit", null);
        Assert.Equal(HttpStatusCode.OK, commitResponse.StatusCode);
        var committed = await commitResponse.Content.ReadFromJsonAsync<StockReservationDto>();
        Assert.Equal("Committed", committed!.Status);

        var afterCommit = await _client.GetAsync($"/api/inventory/{productId}/{location.Id}");
        var itemAfterCommit = await afterCommit.Content.ReadFromJsonAsync<InventoryItemDto>();
        Assert.Equal(12, itemAfterCommit!.OnHand);
        Assert.Equal(0, itemAfterCommit.Reserved);
    }

    [Fact]
    public async Task Reserve_InsufficientStock_ReturnsBadRequest()
    {
        var location = await CreateLocationAsync();
        var productId = Guid.NewGuid();
        await _adminClient.PostAsJsonAsync("/api/inventory/adjust", new AdjustStockCommand(productId, location.Id, 3, "seed"));

        var response = await _serviceClient.PostAsJsonAsync(
            "/api/inventory/reservations",
            new ReserveStockCommand(productId, location.Id, 10, "order-2"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Release_ActiveReservation_ReturnsStockToAvailable()
    {
        var location = await CreateLocationAsync();
        var productId = Guid.NewGuid();
        await _adminClient.PostAsJsonAsync("/api/inventory/adjust", new AdjustStockCommand(productId, location.Id, 10, "seed"));

        var reserveResponse = await _serviceClient.PostAsJsonAsync(
            "/api/inventory/reservations",
            new ReserveStockCommand(productId, location.Id, 4, "order-3"));
        var reservation = await reserveResponse.Content.ReadFromJsonAsync<StockReservationDto>();

        var releaseResponse = await _serviceClient.PostAsync($"/api/inventory/reservations/{reservation!.Id}/release", null);
        Assert.Equal(HttpStatusCode.OK, releaseResponse.StatusCode);

        var afterRelease = await _client.GetAsync($"/api/inventory/{productId}/{location.Id}");
        var item = await afterRelease.Content.ReadFromJsonAsync<InventoryItemDto>();
        Assert.Equal(10, item!.OnHand);
        Assert.Equal(0, item.Reserved);
        Assert.Equal(10, item.Available);
    }

    [Fact]
    public async Task Reservations_SignedInShopperWithNoRole_IsForbiddenAndStockIsUntouched()
    {
        var location = await CreateLocationAsync();
        var productId = Guid.NewGuid();
        await _adminClient.PostAsJsonAsync("/api/inventory/adjust", new AdjustStockCommand(productId, location.Id, 10, "seed"));
        var reserveResponse = await _serviceClient.PostAsJsonAsync(
            "/api/inventory/reservations",
            new ReserveStockCommand(productId, location.Id, 4, "order-forbidden"));
        var reservation = await reserveResponse.Content.ReadFromJsonAsync<StockReservationDto>();

        var reserve = await _shopperClient.PostAsJsonAsync(
            "/api/inventory/reservations",
            new ReserveStockCommand(productId, location.Id, 1, "order-hoarded"));
        var release = await _shopperClient.PostAsync($"/api/inventory/reservations/{reservation!.Id}/release", null);
        var commit = await _shopperClient.PostAsync($"/api/inventory/reservations/{reservation.Id}/commit", null);
        var read = await _shopperClient.GetAsync($"/api/inventory/reservations/{reservation.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, reserve.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, release.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, commit.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, read.StatusCode);

        var afterwards = await _client.GetAsync($"/api/inventory/{productId}/{location.Id}");
        var item = await afterwards.Content.ReadFromJsonAsync<InventoryItemDto>();
        Assert.Equal(4, item!.Reserved);
    }

    [Fact]
    public async Task Reservations_WithoutAuth_ReturnUnauthorized()
    {
        var id = Guid.NewGuid();

        var reserve = await _client.PostAsJsonAsync(
            "/api/inventory/reservations",
            new ReserveStockCommand(Guid.NewGuid(), Guid.NewGuid(), 1, "order-anon"));

        Assert.Equal(HttpStatusCode.Unauthorized, reserve.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.PostAsync($"/api/inventory/reservations/{id}/release", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.PostAsync($"/api/inventory/reservations/{id}/commit", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync($"/api/inventory/reservations/{id}")).StatusCode);
    }

    [Fact]
    public async Task Reservations_AdminCanStillHandleOneByHand()
    {
        var location = await CreateLocationAsync();
        var productId = Guid.NewGuid();
        await _adminClient.PostAsJsonAsync("/api/inventory/adjust", new AdjustStockCommand(productId, location.Id, 10, "seed"));
        var reserveResponse = await _serviceClient.PostAsJsonAsync(
            "/api/inventory/reservations",
            new ReserveStockCommand(productId, location.Id, 3, "order-stuck"));
        var reservation = await reserveResponse.Content.ReadFromJsonAsync<StockReservationDto>();

        Assert.Equal(HttpStatusCode.OK, (await _adminClient.GetAsync($"/api/inventory/reservations/{reservation!.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _adminClient.PostAsync($"/api/inventory/reservations/{reservation.Id}/release", null)).StatusCode);
    }

    private async Task<LocationDto> CreateLocationAsync()
    {
        var response = await _adminClient.PostAsJsonAsync("/api/locations", new CreateLocationCommand($"Location-{Guid.NewGuid():N}", $"WH-{Guid.NewGuid():N}"[..11]));
        return (await response.Content.ReadFromJsonAsync<LocationDto>())!;
    }
}
