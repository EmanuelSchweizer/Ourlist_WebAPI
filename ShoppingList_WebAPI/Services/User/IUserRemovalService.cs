namespace ShoppingList_WebAPI.Services;

public interface IUserRemovalService
{
    // Removes the users together with their lists and tokens.
    Task RemoveAsync(IReadOnlyCollection<int> userIds, CancellationToken ct);
}
