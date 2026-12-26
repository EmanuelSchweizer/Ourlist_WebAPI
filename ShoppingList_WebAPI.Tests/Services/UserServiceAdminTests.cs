using Microsoft.EntityFrameworkCore;
using ShoppingList_WebAPI.Data;
using ShoppingList_WebAPI.DTOs.UserDTOs;
using ShoppingList_WebAPI.Models;
using ShoppingList_WebAPI.Services;
using ShoppingList_WebAPI.Tests.TestHelpers;

namespace ShoppingList_WebAPI.Tests.Services;

public class UserServiceAdminTests : IAsyncLifetime
{
    private readonly AppDbContext _context = TestDbContextFactory.Create();
    private SharedListScenario _scenario = null!;
    private User _placeholder = null!;
    private Role _adminRole = null!;
    private UserService _service = null!;

    public async Task InitializeAsync()
    {
        _scenario = await _context.SeedSharedListAsync();
        _placeholder = await _context.AddDeletedUserPlaceholderAsync();
        _adminRole = new Role { Name = "admin" };
        _context.Roles.Add(_adminRole);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        _service = TestServices.CreateUserService(_context, TestConfiguration.Jwt, new SystemUserProvider(_context));
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task GetAllUsersAsync_ReturnsUsersWithRoleName()
    {
        var result = await _service.GetAllUsersAsync(CancellationToken.None);

        Assert.Equal(4, result.Count);
        Assert.All(result, x => Assert.Equal("user", x.RoleName));
    }

    [Fact]
    public async Task UpdateUserAsync_WhenValid_UpdatesNameEmailAndRole()
    {
        var result = await UpdateAsync(_scenario.Owner.Id, _scenario.Guest.Id, "new@example.com", _adminRole.Id);

        var stored = await FindUserAsync(_scenario.Guest.Id);
        Assert.Equal("Renamed", stored.Name);
        Assert.Equal("new@example.com", stored.Email);
        Assert.Equal(_adminRole.Id, stored.RoleId);
        Assert.Equal("admin", result.RoleName);
    }

    [Fact]
    public async Task UpdateUserAsync_WhenUserNotExists_Throws()
    {
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            UpdateAsync(_scenario.Owner.Id, 999, "new@example.com", _adminRole.Id));
    }

    [Fact]
    public async Task UpdateUserAsync_WhenEmailTaken_Throws()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            UpdateAsync(_scenario.Owner.Id, _scenario.Guest.Id, _scenario.Stranger.Email, _adminRole.Id));

        Assert.Equal("Email is already in use", ex.Message);
    }

    [Fact]
    public async Task UpdateUserAsync_WhenRoleNotExists_Throws()
    {
        var ex = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            UpdateAsync(_scenario.Owner.Id, _scenario.Guest.Id, _scenario.Guest.Email, 999));

        Assert.Equal("Role not found", ex.Message);
    }

    [Fact]
    public async Task UpdateUserAsync_WhenAdminChangesOwnRole_Throws()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            UpdateAsync(_scenario.Owner.Id, _scenario.Owner.Id, _scenario.Owner.Email, _adminRole.Id));

        Assert.NotEqual(_adminRole.Id, (await FindUserAsync(_scenario.Owner.Id)).RoleId);
    }

    [Fact]
    public async Task UpdatePasswordAsync_WhenUserExists_HashesPasswordAndRevokesTokens()
    {
        await AddRefreshTokenAsync(_scenario.Guest.Id);

        await UpdatePasswordAsync(_scenario.Guest.Id);

        var stored = await FindUserAsync(_scenario.Guest.Id);
        Assert.True(BCrypt.Net.BCrypt.Verify("Newpassword123.", stored.Password));
        Assert.NotNull((await _context.RefreshTokens.SingleAsync()).RevokedAt);
    }

    [Fact]
    public async Task UpdatePasswordAsync_WhenUserNotExists_Throws()
    {
        await Assert.ThrowsAsync<KeyNotFoundException>(() => UpdatePasswordAsync(999));
    }

    [Fact]
    public async Task DeleteUserAsync_WhenUserExists_RemovesUser()
    {
        await DeleteAsync(_scenario.Guest.Id);

        Assert.False(await _context.Users.AnyAsync(x => x.Id == _scenario.Guest.Id));
    }

    [Fact]
    public async Task DeleteUserAsync_WhenItemsInForeignList_AssignsThemToPlaceholder()
    {
        await _context.AddItemAsync(_scenario.List, _scenario.Guest, boughtBy: _scenario.Guest);

        await DeleteAsync(_scenario.Guest.Id);

        var item = await _context.ListItems.SingleAsync();
        Assert.Equal(_placeholder.Id, item.CreatedByUserId);
        Assert.Equal(_placeholder.Id, item.BoughtByUserId);
    }

    [Fact]
    public async Task DeleteUserAsync_WhenDeletingSelf_Throws()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _service.DeleteUserAsync(_scenario.Owner.Id, _scenario.Owner.Id, CancellationToken.None));

        Assert.True(await _context.Users.AnyAsync(x => x.Id == _scenario.Owner.Id));
    }

    [Fact]
    public async Task DeleteUserAsync_WhenPlaceholder_Throws()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => DeleteAsync(_placeholder.Id));

        Assert.True(await _context.Users.AnyAsync(x => x.Id == _placeholder.Id));
    }

    [Fact]
    public async Task DeleteUserAsync_WhenUserNotExists_Throws()
    {
        await Assert.ThrowsAsync<KeyNotFoundException>(() => DeleteAsync(999));
    }

    private Task<UserResponse> UpdateAsync(int adminId, int userId, string email, int roleId) =>
        _service.UpdateUserAsync(adminId, userId,
            new UpdateUserRequest { Name = "Renamed", Email = email, RoleId = roleId }, CancellationToken.None);

    private Task UpdatePasswordAsync(int userId) =>
        _service.UpdatePasswordAsync(userId, new UpdateUserPasswordRequest { NewPassword = "Newpassword123." },
            CancellationToken.None);

    private Task DeleteAsync(int userId) =>
        _service.DeleteUserAsync(_scenario.Owner.Id, userId, CancellationToken.None);

    private Task<User> FindUserAsync(int userId) => _context.Users.SingleAsync(x => x.Id == userId);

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
