using Microsoft.EntityFrameworkCore;
using ShoppingList_WebAPI.Data;
using ShoppingList_WebAPI.DTOs.ListItemDTOs;
using ShoppingList_WebAPI.Services.ListItems;
using ShoppingList_WebAPI.Tests.TestHelpers;

namespace ShoppingList_WebAPI.Tests.Services;

public class ListItemsServiceTests
{
    private readonly AppDbContext _context = TestDbContextFactory.Create();
    private readonly FakeHubContext _hub = new();
    private readonly ListItemsService _service;

    public ListItemsServiceTests()
    {
        _service = new ListItemsService(_context, _hub);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AddListItemAsync_WhenUserHasAccess_StoresItemAndNotifiesGroup(bool isGuest)
    {
        var scenario = await _context.SeedSharedListAsync();
        var user = isGuest ? scenario.Guest : scenario.Owner;

        var result = await _service.AddListItemAsync(user.Id, user.Name, scenario.List.Id,
            new AddListItemRequest { Name = "Bread" }, CancellationToken.None);

        var stored = await _context.ListItems.SingleAsync();
        Assert.Equal("Bread", stored.Name);
        Assert.Equal(user.Id, stored.CreatedByUserId);
        Assert.False(stored.Bought);
        Assert.Equal(user.Name, result.CreatedByUser.Name);
        AssertSingleMessage(scenario.List.Id, "ItemAdded", result);
    }

    [Fact]
    public async Task AddListItemAsync_WhenNoAccess_ThrowsWithoutNotification()
    {
        var scenario = await _context.SeedSharedListAsync();

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _service.AddListItemAsync(scenario.Stranger.Id, scenario.Stranger.Name, scenario.List.Id,
                new AddListItemRequest { Name = "Bread" }, CancellationToken.None));

        Assert.Empty(_context.ListItems);
        Assert.Empty(_hub.Messages);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UpdateItemAsync_WhenUserHasAccess_RenamesAndNotifiesGroup(bool isGuest)
    {
        var scenario = await _context.SeedSharedListAsync();
        var item = await _context.AddItemAsync(scenario.List, scenario.Owner);
        var userId = isGuest ? scenario.Guest.Id : scenario.Owner.Id;

        var result = await UpdateAsync(userId, item.ListId, item.Id, "Oat milk", bought: false);

        Assert.Equal("Oat milk", (await _context.ListItems.SingleAsync()).Name);
        Assert.Equal("Owner", result.CreatedByUser.Name);
        AssertSingleMessage(scenario.List.Id, "ItemUpdated", result);
    }

    [Fact]
    public async Task UpdateItemAsync_WhenChecked_SetsBuyer()
    {
        var scenario = await _context.SeedSharedListAsync();
        var item = await _context.AddItemAsync(scenario.List, scenario.Owner);

        var result = await UpdateAsync(scenario.Guest.Id, item.ListId, item.Id, item.Name, bought: true);

        Assert.True(result.Bought);
        Assert.Equal("Guest", result.BoughtByUser?.Name);
        Assert.NotNull(result.BoughtAt);
        Assert.Equal(scenario.Guest.Id, (await _context.ListItems.SingleAsync()).BoughtByUserId);
    }

    [Fact]
    public async Task UpdateItemAsync_WhenUnchecked_ClearsBuyer()
    {
        var scenario = await _context.SeedSharedListAsync();
        var item = await _context.AddItemAsync(scenario.List, scenario.Owner, boughtBy: scenario.Guest);

        var result = await UpdateAsync(scenario.Owner.Id, item.ListId, item.Id, item.Name, bought: false);

        Assert.False(result.Bought);
        Assert.Null(result.BoughtByUser);
        Assert.Null(result.BoughtAt);
        Assert.Null((await _context.ListItems.SingleAsync()).BoughtByUserId);
    }

    [Fact]
    public async Task UpdateItemAsync_WhenAlreadyChecked_KeepsOriginalBuyer()
    {
        var scenario = await _context.SeedSharedListAsync();
        var item = await _context.AddItemAsync(scenario.List, scenario.Owner, boughtBy: scenario.Guest);

        var result = await UpdateAsync(scenario.Owner.Id, item.ListId, item.Id, "Oat milk", bought: true);

        Assert.Equal("Guest", result.BoughtByUser?.Name);
        Assert.Equal(item.BoughtAt, result.BoughtAt);
    }

    [Fact]
    public async Task UpdateItemAsync_WhenNoAccess_ThrowsAndKeepsItem()
    {
        var scenario = await _context.SeedSharedListAsync();
        var item = await _context.AddItemAsync(scenario.List, scenario.Owner);

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            UpdateAsync(scenario.Stranger.Id, item.ListId, item.Id, "Oat milk", bought: true));

        Assert.Equal("Milk", (await _context.ListItems.SingleAsync()).Name);
        Assert.Empty(_hub.Messages);
    }

    [Fact]
    public async Task UpdateItemAsync_WhenItemBelongsToAnotherList_Throws()
    {
        var scenario = await _context.SeedSharedListAsync();
        var item = await _context.AddItemAsync(scenario.List, scenario.Owner);
        var otherList = await _context.AddListAsync(scenario.Stranger, "Other");

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            UpdateAsync(scenario.Stranger.Id, otherList.Id, item.Id, "Oat milk", bought: false));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeleteItemAsync_WhenUserHasAccess_RemovesItemAndNotifiesGroup(bool isGuest)
    {
        var scenario = await _context.SeedSharedListAsync();
        var item = await _context.AddItemAsync(scenario.List, scenario.Owner);
        var userId = isGuest ? scenario.Guest.Id : scenario.Owner.Id;

        await _service.DeleteItemAsync(userId, item.ListId, item.Id, CancellationToken.None);

        Assert.Empty(_context.ListItems);
        var message = Assert.Single(_hub.Messages);
        Assert.Equal($"list-{item.ListId}", message.Group);
        Assert.Equal("ItemDeleted", message.Method);
        // The payload is an anonymous type, so compare its printed form.
        Assert.Equal($"{{ listId = {item.ListId}, itemId = {item.Id} }}", message.Payload?.ToString());
    }

    [Fact]
    public async Task DeleteItemAsync_WhenNoAccess_ThrowsAndKeepsItem()
    {
        var scenario = await _context.SeedSharedListAsync();
        var item = await _context.AddItemAsync(scenario.List, scenario.Owner);

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _service.DeleteItemAsync(scenario.Stranger.Id, item.ListId, item.Id, CancellationToken.None));

        Assert.Single(_context.ListItems);
        Assert.Empty(_hub.Messages);
    }

    private Task<ListItemResponse> UpdateAsync(int userId, int listId, int itemId, string name, bool bought) =>
        _service.UpdateItemAsync(userId, listId, itemId,
            new UpdateListItemRequest { Name = name, Bought = bought }, CancellationToken.None);

    private void AssertSingleMessage(int listId, string method, ListItemResponse payload)
    {
        var message = Assert.Single(_hub.Messages);
        Assert.Equal($"list-{listId}", message.Group);
        Assert.Equal(method, message.Method);
        Assert.Same(payload, message.Payload);
    }
}
