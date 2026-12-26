using System.IdentityModel.Tokens.Jwt;
using Microsoft.EntityFrameworkCore;
using ShoppingList_WebAPI.Data;
using ShoppingList_WebAPI.DTOs.RefreshTokenDTOs;
using ShoppingList_WebAPI.DTOs.UserDTOs;
using ShoppingList_WebAPI.Models;
using ShoppingList_WebAPI.Services;
using ShoppingList_WebAPI.Tests.TestHelpers;

namespace ShoppingList_WebAPI.Tests.Services;

public class UserServiceAuthTests
{
    private const string Password = "Validpassword123.";

    private readonly AppDbContext _context = TestDbContextFactory.Create();
    private readonly UserService _service;

    public UserServiceAuthTests()
    {
        _service = TestServices.CreateUserService(_context, TestConfiguration.Jwt, null!);
    }

    [Fact]
    public async Task SignInAsync_WhenCredentialsValid_ReturnsUserAndTokens()
    {
        var user = await SeedUserAsync();

        var result = await SignInAsync(user.Email, Password);

        Assert.Equal(user.Id, result.User.Id);
        Assert.Equal("user", result.User.RoleName);
        Assert.Equal(user.Email, ReadClaim(result.Token, "email"));
        Assert.NotEmpty(result.RefreshToken);
        Assert.Single(_context.RefreshTokens);
    }

    [Theory]
    [InlineData("owner@example.com", "Wrongpassword123.")]
    [InlineData("nobody@example.com", Password)]
    public async Task SignInAsync_WhenCredentialsInvalid_Throws(string email, string password)
    {
        await SeedUserAsync();

        var ex = await Assert.ThrowsAsync<UnauthorizedAccessException>(() => SignInAsync(email, password));

        Assert.Equal("Invalid credentials", ex.Message);
        Assert.Empty(_context.RefreshTokens);
    }

    [Fact]
    public async Task RefreshTokenAsync_WhenTokenActive_RotatesToken()
    {
        var user = await SeedUserAsync();
        var signIn = await SignInAsync(user.Email, Password);

        var result = await RefreshAsync(signIn.RefreshToken);

        Assert.NotEqual(signIn.RefreshToken, result.RefreshToken);
        Assert.Equal(user.Email, ReadClaim(result.Token, "email"));
        Assert.Equal(2, await _context.RefreshTokens.CountAsync());
        Assert.Equal(1, await _context.RefreshTokens.CountAsync(x => x.RevokedAt == null));
    }

    [Fact]
    public async Task RefreshTokenAsync_WhenTokenUnknown_Throws()
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => RefreshAsync("unknown"));
    }

    [Fact]
    public async Task RefreshTokenAsync_WhenTokenExpired_Throws()
    {
        var user = await SeedUserAsync();
        var signIn = await SignInAsync(user.Email, Password);
        (await _context.RefreshTokens.SingleAsync()).ExpiresAt = DateTime.UtcNow.AddMinutes(-1);
        await _context.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<UnauthorizedAccessException>(() => RefreshAsync(signIn.RefreshToken));

        Assert.Equal("Refresh token is expired", ex.Message);
        Assert.Single(_context.RefreshTokens);
    }

    [Fact]
    public async Task RefreshTokenAsync_WhenTokenReused_RevokesAllTokensOfUser()
    {
        var user = await SeedUserAsync();
        var signIn = await SignInAsync(user.Email, Password);
        await RefreshAsync(signIn.RefreshToken);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => RefreshAsync(signIn.RefreshToken));

        Assert.False(await _context.RefreshTokens.AnyAsync(x => x.RevokedAt == null));
    }

    [Fact]
    public async Task LogoutAsync_WhenTokenKnown_RevokesOnlyThatToken()
    {
        var user = await SeedUserAsync();
        var first = await SignInAsync(user.Email, Password);
        await SignInAsync(user.Email, Password);

        await LogoutAsync(first.RefreshToken);

        Assert.Equal(1, await _context.RefreshTokens.CountAsync(x => x.RevokedAt == null));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => RefreshAsync(first.RefreshToken));
    }

    [Fact]
    public async Task LogoutAsync_WhenTokenUnknown_DoesNothing()
    {
        var user = await SeedUserAsync();
        await SignInAsync(user.Email, Password);

        await LogoutAsync("unknown");

        Assert.Null((await _context.RefreshTokens.SingleAsync()).RevokedAt);
    }

    [Fact]
    public async Task ResolveOrCreateUserAsync_WhenUserExists_ReturnsExistingUser()
    {
        var user = await SeedUserAsync();
        var usersBefore = await _context.Users.CountAsync();

        var result = await ResolveAsync(user.Email, "Another name");

        Assert.Equal(user.Id, result.User.Id);
        Assert.Equal("Owner", result.User.Name);
        Assert.Equal(usersBefore, await _context.Users.CountAsync());
    }

    [Fact]
    public async Task ResolveOrCreateUserAsync_WhenUserUnknown_CreatesUserWithUserRole()
    {
        await SeedUserAsync();

        var result = await ResolveAsync("new@example.com", "New");

        var stored = await _context.Users.SingleAsync(x => x.Email == "new@example.com");
        Assert.Equal("New", stored.Name);
        Assert.Equal("user", result.User.RoleName);
        Assert.StartsWith("$2", stored.Password);
    }

    [Fact]
    public async Task ResolveOrCreateUserAsync_WhenUserRoleMissing_Throws()
    {
        await Assert.ThrowsAsync<KeyNotFoundException>(() => ResolveAsync("new@example.com", "New"));

        Assert.Empty(_context.Users);
    }

    private async Task<User> SeedUserAsync()
    {
        var owner = (await _context.SeedSharedListAsync()).Owner;
        var stored = await _context.Users.SingleAsync(x => x.Id == owner.Id);
        stored.Password = BCrypt.Net.BCrypt.HashPassword(Password);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        return stored;
    }

    private Task<SignInUserResponse> SignInAsync(string email, string password) =>
        _service.SignInAsync(new SignInUserRequest { Email = email, Password = password }, CancellationToken.None);

    private Task<SignInUserResponse> ResolveAsync(string email, string name) =>
        _service.ResolveOrCreateUserAsync(new ResolveUserRequest { Email = email, Name = name },
            CancellationToken.None);

    private Task<RefreshTokenResponse> RefreshAsync(string refreshToken) =>
        _service.RefreshTokenAsync(new RefreshTokenRequest { RefreshToken = refreshToken }, CancellationToken.None);

    private Task LogoutAsync(string refreshToken) =>
        _service.LogoutAsync(new RefreshTokenRequest { RefreshToken = refreshToken }, CancellationToken.None);

    private static string ReadClaim(string token, string type) =>
        new JwtSecurityTokenHandler().ReadJwtToken(token).Claims.First(c => c.Type == type).Value;
}
