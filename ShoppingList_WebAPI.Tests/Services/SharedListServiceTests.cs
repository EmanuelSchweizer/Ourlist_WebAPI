using Microsoft.EntityFrameworkCore;
using ShoppingList_WebAPI.Data;
using ShoppingList_WebAPI.DTOs.SharedListDTOs;
using ShoppingList_WebAPI.Models;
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

    [Fact]
    public async Task ShareListAsync_WhenDemoUserSharesWithOwnBuddy_AddsShare()
    {
        var (demoUser, list) = await SeedDemoListAsync();
        var buddy = await _context.AddDemoUserAsync("Buddy", demoUser.DemoSessionId!.Value);

        await ShareAsync(demoUser.Id, list.Id, buddy.Email);

        Assert.True(await _context.SharedLists.AnyAsync(x => x.ListId == list.Id && x.UserId == buddy.Id));
    }

    [Fact]
    public async Task ShareListAsync_WhenDemoUserSharesWithRealUser_ThrowsAsUnknownEmail()
    {
        var (demoUser, list) = await SeedDemoListAsync();

        await AssertEmailNotFoundAsync(demoUser.Id, list.Id, "stranger@example.com");
    }

    [Fact]
    public async Task ShareListAsync_WhenDemoUserSharesWithOtherDemo_ThrowsAsUnknownEmail()
    {
        var (demoUser, list) = await SeedDemoListAsync();
        var otherDemo = await _context.AddDemoUserAsync("Other", Guid.NewGuid());

        await AssertEmailNotFoundAsync(demoUser.Id, list.Id, otherDemo.Email);
    }

    [Fact]
    public async Task ShareListAsync_WhenRealUserSharesWithDemoUser_ThrowsAsUnknownEmail()
    {
        var scenario = await _context.SeedSharedListAsync();
        var demoUser = await _context.AddDemoUserAsync("Demo", Guid.NewGuid());

        await AssertEmailNotFoundAsync(scenario.Owner.Id, scenario.List.Id, demoUser.Email);
    }

    private async Task<(User DemoUser, ShoppingList List)> SeedDemoListAsync()
    {
        await _context.SeedSharedListAsync();
        var demoUser = await _context.AddDemoUserAsync("Demo", Guid.NewGuid());
        var list = await _context.AddListAsync(demoUser, "Demo list");

        return (demoUser, list);
    }

    private async Task AssertEmailNotFoundAsync(int ownerId, int listId, string email)
    {
        var ex = await Assert.ThrowsAsync<KeyNotFoundException>(() => ShareAsync(ownerId, listId, email));

        Assert.Equal("Email not found", ex.Message);
        Assert.False(await _context.SharedLists.AnyAsync(x => x.ListId == listId && x.User.Email == email));
    }

    private Task ShareAsync(int ownerId, int listId, string email) =>
        _service.ShareListAsync(ownerId, listId, new SharedListRequest { Email = email }, CancellationToken.None);
}
