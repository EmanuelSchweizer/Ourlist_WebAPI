using ShoppingList_WebAPI.DTOs.UserDTOs;

namespace ShoppingList_WebAPI.Services.Demo;

public interface IDemoService
{
    Task<SignInUserResponse> CreateAsync(CancellationToken ct);
    Task DeleteSessionAsync(Guid sessionId, CancellationToken ct);
    Task DeleteExpiredAsync(CancellationToken ct);
}
