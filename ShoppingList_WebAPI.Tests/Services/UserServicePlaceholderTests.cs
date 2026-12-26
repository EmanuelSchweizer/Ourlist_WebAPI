using Microsoft.EntityFrameworkCore;
using ShoppingList_WebAPI.Data;
using ShoppingList_WebAPI.DTOs.UserDTOs;
using ShoppingList_WebAPI.Models;
using ShoppingList_WebAPI.Services;
using ShoppingList_WebAPI.Tests.TestHelpers;

namespace ShoppingList_WebAPI.Tests.Services;

/// <summary>
/// The placeholder for deleted users must never be changed or signed in to.
/// </summary>
public class UserServicePlaceholderTests : IAsyncLifetime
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
    public async Task UpdateUserAsync_WhenPlaceholder_ThrowsAndKeepsEmail()
    {
        var request = new UpdateUserRequest
        {
            Name = "Renamed",
            Email = "renamed@example.com",
            RoleId = _placeholder.RoleId
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _service.UpdateUserAsync(_scenario.Owner.Id, _placeholder.Id, request, CancellationToken.None));

        Assert.Equal(SeedData.DeletedUserEmail, (await FindPlaceholderAsync()).Email);
    }

    [Fact]
    public async Task UpdatePasswordAsync_WhenPlaceholder_ThrowsAndKeepsPassword()
    {
        var request = new UpdateUserPasswordRequest { NewPassword = "Newpassword123." };

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _service.UpdatePasswordAsync(_placeholder.Id, request, CancellationToken.None));

        Assert.Equal("!", (await FindPlaceholderAsync()).Password);
    }

    [Fact]
    public async Task ResolveOrCreateUserAsync_WhenPlaceholderEmail_ThrowsWithoutTokens()
    {
        var request = new ResolveUserRequest { Email = SeedData.DeletedUserEmail, Name = "x" };

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _service.ResolveOrCreateUserAsync(request, CancellationToken.None));

        Assert.Empty(_context.RefreshTokens);
    }

    [Fact]
    public async Task SignInAsync_WhenPlaceholderEmail_ThrowsInvalidCredentials()
    {
        var request = new SignInUserRequest { Email = SeedData.DeletedUserEmail, Password = "Anypassword123." };

        var ex = await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _service.SignInAsync(request, CancellationToken.None));

        Assert.Equal("Invalid credentials", ex.Message);
    }

    private Task<User> FindPlaceholderAsync() => _context.Users.SingleAsync(x => x.Id == _placeholder.Id);
}
