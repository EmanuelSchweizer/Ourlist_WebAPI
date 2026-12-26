using System.IdentityModel.Tokens.Jwt;
using Microsoft.EntityFrameworkCore;
using ShoppingList_WebAPI.Data;
using ShoppingList_WebAPI.DTOs.RefreshTokenDTOs;
using ShoppingList_WebAPI.DTOs.UserDTOs;
using ShoppingList_WebAPI.Models;
using ShoppingList_WebAPI.Services;
using ShoppingList_WebAPI.Services.Tokens;
using ShoppingList_WebAPI.Tests.TestHelpers;

namespace ShoppingList_WebAPI.Tests.Services;

public class UserServiceDemoTests : IAsyncLifetime
{
    private readonly AppDbContext _context = TestDbContextFactory.Create();
    private readonly Guid _sessionId = Guid.NewGuid();
    private SharedListScenario _scenario = null!;
    private UserService _service = null!;
    private TokenService _tokenService = null!;

    public async Task InitializeAsync()
    {
        _scenario = await _context.SeedSharedListAsync();
        await _context.AddDeletedUserPlaceholderAsync();
        _service = TestServices.CreateUserService(_context, TestConfiguration.Jwt,
            new SystemUserProvider(_context));
        _tokenService = new TokenService(_context, TestConfiguration.Jwt);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task LogoutAsync_WhenDemoUser_DeletesTheWholeDemoSession()
    {
        var demoUser = await _context.AddDemoUserAsync("Demo", _sessionId);
        await _context.AddDemoUserAsync("Buddy", _sessionId);
        var refreshToken = await CreateRefreshTokenAsync(demoUser);

        await LogoutAsync(refreshToken);

        Assert.False(await _context.Users.AnyAsync(x => x.DemoSessionId != null));
        Assert.Empty(_context.RefreshTokens);
    }

    [Fact]
    public async Task LogoutAsync_WhenRealUser_KeepsUser()
    {
        var refreshToken = await CreateRefreshTokenAsync(_scenario.Owner);

        await LogoutAsync(refreshToken);

        Assert.True(await _context.Users.AnyAsync(x => x.Id == _scenario.Owner.Id));
        Assert.NotNull((await _context.RefreshTokens.SingleAsync()).RevokedAt);
    }

    [Fact]
    public async Task SignInAsync_WhenDemoUser_ThrowsUnauthorized()
    {
        var demoUser = await _context.AddDemoUserAsync("Demo", _sessionId);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _service.SignInAsync(
            new SignInUserRequest { Email = demoUser.Email, Password = "anything" }, CancellationToken.None));
    }

    [Fact]
    public async Task ResolveOrCreateUserAsync_WhenDemoUser_ThrowsUnauthorized()
    {
        var demoUser = await _context.AddDemoUserAsync("Demo", _sessionId);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _service.ResolveOrCreateUserAsync(
            new ResolveUserRequest { Email = demoUser.Email, Name = "Demo" }, CancellationToken.None));
    }

    [Fact]
    public async Task RefreshTokenAsync_WhenDemoUser_TokensDoNotOutliveTheDemo()
    {
        var expiresAt = DateTime.UtcNow.AddMinutes(5);
        var demoUser = await _context.AddDemoUserAsync("Demo", _sessionId, expiresAt);
        var refreshToken = await CreateRefreshTokenAsync(demoUser);

        var result = await _service.RefreshTokenAsync(
            new RefreshTokenRequest { RefreshToken = refreshToken }, CancellationToken.None);

        var accessToken = new JwtSecurityTokenHandler().ReadJwtToken(result.Token);
        Assert.InRange(accessToken.ValidTo, expiresAt.AddSeconds(-1), expiresAt);
        var newRefreshToken = await _context.RefreshTokens.SingleAsync(x => x.RevokedAt == null);
        Assert.Equal(expiresAt, newRefreshToken.ExpiresAt);
    }

    private async Task<string> CreateRefreshTokenAsync(User user)
    {
        var refreshToken = await _tokenService.CreateRefreshTokenAsync(user, CancellationToken.None);
        _context.ChangeTracker.Clear();
        return refreshToken;
    }

    private Task LogoutAsync(string refreshToken) =>
        _service.LogoutAsync(new RefreshTokenRequest { RefreshToken = refreshToken }, CancellationToken.None);
}
