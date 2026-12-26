using Microsoft.EntityFrameworkCore;
using ShoppingList_WebAPI.Data;
using ShoppingList_WebAPI.DTOs.ListDTOs;
using ShoppingList_WebAPI.Services;
using ShoppingList_WebAPI.Tests.TestHelpers;

namespace ShoppingList_WebAPI.Tests.Services;

public class ShoppingListServiceTests
{
    private readonly AppDbContext _context = TestDbContextFactory.Create();
    private readonly ShoppingListService _service;

    public ShoppingListServiceTests()
    {
        _service = new ShoppingListService(_context);
    }

    [Fact]
    public async Task GetAllListsAsync_WhenOwner_ReturnsListWithOwnerAndItems()
    {
        var scenario = await _context.SeedSharedListAsync();
        await _context.AddItemAsync(scenario.List, scenario.Owner, boughtBy: scenario.Guest);

        var result = await _service.GetAllListsAsync(scenario.Owner.Id, CancellationToken.None);

        var list = Assert.Single(result);
        Assert.Equal("Groceries", list.Name);
        Assert.Equal(scenario.Owner.Email, list.OwnerEmail);
        var item = Assert.Single(list.Items);
        Assert.Equal("Owner", item.CreatedByUser.Name);
        Assert.Equal("Guest", item.BoughtByUser?.Name);
    }

    [Fact]
    public async Task GetAllListsAsync_WhenListIsShared_ReturnsItToGuest()
    {
        var scenario = await _context.SeedSharedListAsync();

        var result = await _service.GetAllListsAsync(scenario.Guest.Id, CancellationToken.None);

        Assert.Equal(scenario.List.Id, Assert.Single(result).Id);
    }

    [Fact]
    public async Task GetAllListsAsync_WhenNoAccess_ReturnsEmptyList()
    {
        var scenario = await _context.SeedSharedListAsync();

        var result = await _service.GetAllListsAsync(scenario.Stranger.Id, CancellationToken.None);

        Assert.Empty(result);
    }

    [Fact]
    public async Task CreateListAsync_WhenUserExists_StoresListForOwner()
    {
        var scenario = await _context.SeedSharedListAsync();
        var request = new CreateShoppingListRequest { Name = "Hardware" };

        var result = await _service.CreateListAsync(scenario.Stranger.Id, request, CancellationToken.None);

        var stored = await _context.ShoppingLists.SingleAsync(x => x.Id == result.Id);
        Assert.Equal("Hardware", stored.Name);
        Assert.Equal(scenario.Stranger.Id, stored.OwnerId);
        Assert.Equal(scenario.Stranger.Email, result.OwnerEmail);
        Assert.Empty(result.Items);
    }

    [Fact]
    public async Task CreateListAsync_WhenUserNotExists_Throws()
    {
        var request = new CreateShoppingListRequest { Name = "Hardware" };

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _service.CreateListAsync(999, request, CancellationToken.None));

        Assert.Empty(_context.ShoppingLists);
    }

    [Fact]
    public async Task UpdateListAsync_WhenOwner_RenamesList()
    {
        var scenario = await _context.SeedSharedListAsync();
        var request = new UpdateShoppingListRequest { Name = "Weekend" };

        var result = await _service.UpdateListAsync(scenario.Owner.Id, scenario.List.Id, request,
            CancellationToken.None);

        Assert.Equal("Weekend", result.Name);
        Assert.Equal("Weekend", (await _context.ShoppingLists.SingleAsync()).Name);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UpdateListAsync_WhenNotOwner_ThrowsAndKeepsName(bool isGuest)
    {
        var scenario = await _context.SeedSharedListAsync();
        var userId = isGuest ? scenario.Guest.Id : scenario.Stranger.Id;
        var request = new UpdateShoppingListRequest { Name = "Weekend" };

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _service.UpdateListAsync(userId, scenario.List.Id, request, CancellationToken.None));

        Assert.Equal("Groceries", (await _context.ShoppingLists.SingleAsync()).Name);
    }

    [Fact]
    public async Task DeleteListAsync_WhenOwner_RemovesList()
    {
        var scenario = await _context.SeedSharedListAsync();

        await _service.DeleteListAsync(scenario.Owner.Id, scenario.List.Id, CancellationToken.None);

        Assert.Empty(_context.ShoppingLists);
    }

    [Fact]
    public async Task DeleteListAsync_WhenGuest_RemovesOnlyTheShare()
    {
        var scenario = await _context.SeedSharedListAsync();

        await _service.DeleteListAsync(scenario.Guest.Id, scenario.List.Id, CancellationToken.None);

        Assert.Single(_context.ShoppingLists);
        Assert.Empty(_context.SharedLists);
    }

    [Fact]
    public async Task DeleteListAsync_WhenNoAccess_Throws()
    {
        var scenario = await _context.SeedSharedListAsync();

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _service.DeleteListAsync(scenario.Stranger.Id, scenario.List.Id, CancellationToken.None));

        Assert.Single(_context.ShoppingLists);
        Assert.Single(_context.SharedLists);
    }
}
