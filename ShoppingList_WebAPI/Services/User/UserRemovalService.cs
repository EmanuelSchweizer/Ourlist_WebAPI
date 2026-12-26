using Microsoft.EntityFrameworkCore;
using ShoppingList_WebAPI.Data;

namespace ShoppingList_WebAPI.Services;

public class UserRemovalService(AppDbContext context, ISystemUserProvider systemUserProvider) : IUserRemovalService
{
    public async Task RemoveAsync(IReadOnlyCollection<int> userIds, CancellationToken ct)
    {
        var users = await context.Users
            .Include(x => x.OwnedLists).ThenInclude(x => x.Items)
            .Include(x => x.OwnedLists).ThenInclude(x => x.SharedWith)
            .Include(x => x.SharedLists)
            .Include(x => x.RefreshTokens)
            .Where(x => userIds.Contains(x.Id))
            .AsSplitQuery()
            .ToListAsync(ct);

        await AssignForeignItemsToPlaceholderAsync(userIds, ct);

        // The database restricts deleting a user who still has items, so they have to go first.
        context.ListItems.RemoveRange(users.SelectMany(user => user.OwnedLists).SelectMany(list => list.Items));
        context.Users.RemoveRange(users);
        await context.SaveChangesAsync(ct);
    }

    // Items in lists of other users stay there and belong to the placeholder afterwards.
    private async Task AssignForeignItemsToPlaceholderAsync(IReadOnlyCollection<int> userIds, CancellationToken ct)
    {
        var items = await context.ListItems
            .Where(i => !userIds.Contains(i.ShoppingList.OwnerId) &&
                        (userIds.Contains(i.CreatedByUserId) ||
                         i.BoughtByUserId != null && userIds.Contains(i.BoughtByUserId.Value)))
            .ToListAsync(ct);

        foreach (var item in items)
        {
            if (userIds.Contains(item.CreatedByUserId))
                item.CreatedByUserId = systemUserProvider.DeletedUserId;
            if (item.BoughtByUserId is { } buyerId && userIds.Contains(buyerId))
                item.BoughtByUserId = systemUserProvider.DeletedUserId;
        }
    }
}
