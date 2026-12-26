using ShoppingList_WebAPI.DTOs.UserDTOs;
using ShoppingList_WebAPI.Models;

namespace ShoppingList_WebAPI.Services.Tokens;

public interface ITokenService
{
    // The user must have its Role loaded.
    Task<SignInUserResponse> CreateSignInResponseAsync(User user, CancellationToken ct);
    string CreateAccessToken(User user);
    Task<string> CreateRefreshTokenAsync(User user, CancellationToken ct);
    string HashRefreshToken(string refreshToken);
}
