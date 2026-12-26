using Microsoft.EntityFrameworkCore;
using ShoppingList_WebAPI.Data;
using ShoppingList_WebAPI.DTOs.SharedListDTOs;
using ShoppingList_WebAPI.Services.SharedLists;
using ShoppingList_WebAPI.Tests.TestHelpers;

namespace ShoppingList_WebAPI.Tests.Services;

public class SharedListServiceTests
{
    private readonly AppDbContext _context = TestDbContextFactory.Create();
    private readonly SharedListService _service;

    public SharedListServiceTests()
    {
        _service = new SharedListService(_context);
    }

    [Fact]
    public async Task GetSharedUserList_WhenOwner_ReturnsSharedUsers()
    {
        var scenario = await _context.SeedSharedListAsync();

        var result = await _service.GetSharedUserList(scenario.Owner.Id, scenario.List.Id, CancellationToken.None);

        Assert.Equal(scenario.List.Id, result.listId);
        var user = Assert.Single(result.SharedUsers);
        Assert.Equal(scenario.Guest.Id, user.Id);
        Assert.Equal("Guest", user.Name);
        Assert.Equal(scenario.Guest.Email, user.Email);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetSharedUserList_WhenNotOwner_Throws(bool isGuest)
    {
        var scenario = await _context.SeedSharedListAsync();
        var userId = isGuest ? scenario.Guest.Id : scenario.Stranger.Id;

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _service.GetSharedUserList(userId, scenario.List.Id, CancellationToken.None));
    }

    [Fact]
    public async Task ShareListAsync_WhenOwner_AddsShare()
    {
        var scenario = await _context.SeedSharedListAsync();

        await ShareAsync(scenario.Owner.Id, scenario.List.Id, scenario.Stranger.Email);

        Assert.True(await _context.SharedLists.AnyAsync(x =>
            x.ListId == scenario.List.Id && x.UserId == scenario.Stranger.Id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ShareListAsync_WhenNotOwner_Throws(bool isGuest)
    {
        var scenario = await _context.SeedSharedListAsync();
        var userId = isGuest ? scenario.Guest.Id : scenario.Stranger.Id;

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            ShareAsync(userId, scenario.List.Id, scenario.Stranger.Email));

        Assert.Single(_context.SharedLists);
    }

    [Fact]
    public async Task ShareListAsync_WhenEmailUnknown_Throws()
    {
        var scenario = await _context.SeedSharedListAsync();

        var ex = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            ShareAsync(scenario.Owner.Id, scenario.List.Id, "nobody@example.com"));

        Assert.Equal("Email not found", ex.Message);
    }

    [Fact]
    public async Task ShareListAsync_WhenSharingWithSelf_Throws()
    {
        var scenario = await _context.SeedSharedListAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ShareAsync(scenario.Owner.Id, scenario.List.Id, scenario.Owner.Email));

        Assert.Equal("You cannot share a list with yourself", ex.Message);
    }

    [Fact]
    public async Task ShareListAsync_WhenAlreadyShared_Throws()
    {
        var scenario = await _context.SeedSharedListAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ShareAsync(scenario.Owner.Id, scenario.List.Id, scenario.Guest.Email));

        Assert.Equal("List is already shared with this user", ex.Message);
        Assert.Single(_context.SharedLists);
    }

    [Fact]
    public async Task UnShareListAsync_WhenOwner_RemovesShare()
    {
        var scenario = await _context.SeedSharedListAsync();

        await _service.UnShareListAsync(scenario.Owner.Id, scenario.List.Id, scenario.Guest.Id,
            CancellationToken.None);

        Assert.Empty(_context.SharedLists);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnShareListAsync_WhenNotOwner_ThrowsAndKeepsShare(bool isGuest)
    {
        var scenario = await _context.SeedSharedListAsync();
        var userId = isGuest ? scenario.Guest.Id : scenario.Stranger.Id;

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _service.UnShareListAsync(userId, scenario.List.Id, scenario.Guest.Id, CancellationToken.None));

        Assert.Single(_context.SharedLists);
    }

    private Task ShareAsync(int ownerId, int listId, string email) =>
        _service.ShareListAsync(ownerId, listId, new SharedListRequest { Email = email }, CancellationToken.None);
}
