using Microsoft.EntityFrameworkCore;
using ShoppingList_WebAPI.Data;
using ShoppingList_WebAPI.Models;
using ShoppingList_WebAPI.Services;
using ShoppingList_WebAPI.Tests.TestHelpers;

namespace ShoppingList_WebAPI.Tests.Services;

public class UserServiceDeleteAccountTests : IAsyncLifetime
{
    private readonly AppDbContext _context = TestDbContextFactory.Create();
    private SharedListScenario _scenario = null!;
    private User _placeholder = null!;
    private UserService _service = null!;

    public async Task InitializeAsync()
    {
        _scenario = await _context.SeedSharedListAsync();
        _placeholder = await _context.AddDeletedUserPlaceholderAsync();
        _service = TestServices.CreateUserService(_context, TestConfiguration.Jwt, new SystemUserProvider(_context));
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task DeleteOwnAccountAsync_RemovesUserWithOwnListsAndTheirItems()
    {
        await _context.AddItemAsync(_scenario.List, _scenario.Owner);
        await _context.AddItemAsync(_scenario.List, _scenario.Guest, _scenario.Guest);

        await DeleteOwnAccountAsync(_scenario.Owner.Id);

        Assert.False(await _context.Users.AnyAsync(x => x.Id == _scenario.Owner.Id));
        Assert.Empty(_context.ShoppingLists);
        Assert.Empty(_context.ListItems);
        Assert.Empty(_context.SharedLists);
    }

    [Fact]
    public async Task DeleteOwnAccountAsync_WhenItemsInForeignList_AssignsThemToPlaceholder()
    {
        var item = await _context.AddItemAsync(_scenario.List, _scenario.Guest, _scenario.Guest);

        await DeleteOwnAccountAsync(_scenario.Guest.Id);

        var kept = await _context.ListItems.SingleAsync(x => x.Id == item.Id);
        Assert.Equal(_placeholder.Id, kept.CreatedByUserId);
        Assert.Equal(_placeholder.Id, kept.BoughtByUserId);
    }

    [Fact]
    public async Task DeleteOwnAccountAsync_RemovesSharesAndRefreshTokensOfTheUser()
    {
        await AddRefreshTokenAsync(_scenario.Guest.Id);

        await DeleteOwnAccountAsync(_scenario.Guest.Id);

        Assert.Empty(_context.SharedLists);
        Assert.Empty(_context.RefreshTokens);
    }

    [Fact]
    public async Task DeleteOwnAccountAsync_KeepsListsAndUsersOfOthers()
    {
        await DeleteOwnAccountAsync(_scenario.Stranger.Id);

        Assert.Single(_context.ShoppingLists);
        Assert.Single(_context.SharedLists);
        Assert.True(await _context.Users.AnyAsync(x => x.Id == _scenario.Owner.Id));
    }

    [Theory]
    [InlineData("admin")]
    [InlineData("demoAdmin")]
    public async Task DeleteOwnAccountAsync_WhenAdminRole_ThrowsAndKeepsUser(string roleName)
    {
        var user = await _context.Users.SingleAsync(x => x.Id == _scenario.Stranger.Id);
        user.Role = new Role { Name = roleName };
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        await Assert.ThrowsAsync<InvalidOperationException>(() => DeleteOwnAccountAsync(user.Id));

        Assert.True(await _context.Users.AnyAsync(x => x.Id == user.Id));
    }

    [Fact]
    public async Task DeleteOwnAccountAsync_WhenPlaceholder_Throws()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => DeleteOwnAccountAsync(_placeholder.Id));
    }

    [Fact]
    public async Task DeleteOwnAccountAsync_WhenUserNotExists_Throws()
    {
        await Assert.ThrowsAsync<KeyNotFoundException>(() => DeleteOwnAccountAsync(999));
    }

    [Fact]
    public async Task DeleteUserAsync_WhenUserHasItemsInOwnList_RemovesListsAndItems()
    {
        await _context.AddItemAsync(_scenario.List, _scenario.Owner);

        await _service.DeleteUserAsync(_scenario.Stranger.Id, _scenario.Owner.Id, CancellationToken.None);

        Assert.Empty(_context.ShoppingLists);
        Assert.Empty(_context.ListItems);
    }

    private Task DeleteOwnAccountAsync(int userId) =>
        _service.DeleteOwnAccountAsync(userId, CancellationToken.None);

    private async Task AddRefreshTokenAsync(int userId)
    {
        _context.RefreshTokens.Add(new RefreshToken
        {
            UserId = userId,
            TokenHash = "hash",
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddDays(1)
        });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
    }
}
