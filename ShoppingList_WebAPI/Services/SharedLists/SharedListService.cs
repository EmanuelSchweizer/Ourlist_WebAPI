using System.Buffers.Text;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using ShoppingList_WebAPI.Data;
using ShoppingList_WebAPI.DTOs.SharedListDTOs;
using ShoppingList_WebAPI.Models;
using ShoppingList_WebAPI.Services.Tokens;

namespace ShoppingList_WebAPI.Services.SharedLists;

public class SharedListService(AppDbContext context) : ISharedListService
{
    public static readonly TimeSpan InviteLifetime = TimeSpan.FromDays(7);

    public async Task<InviteLinkResponse> CreateInviteAsync(int ownerId, int listId, CancellationToken ct)
    {
        var list = await context.ShoppingLists
                       .FirstOrDefaultAsync(x => x.Id == listId && x.OwnerId == ownerId, ct)
                   ?? throw new KeyNotFoundException("List not found");

        // URL safe, because the token ends up in the path of the link.
        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var expiresAt = DateTime.UtcNow + InviteLifetime;
        list.InviteTokenHash = SecureToken.Hash(token);
        list.InviteExpiresAt = expiresAt;
        await context.SaveChangesAsync(ct);

        return new InviteLinkResponse { Token = token, ExpiresAt = expiresAt };
    }

    public async Task<JoinListResponse> JoinAsync(int userId, string token, CancellationToken ct)
    {
        var tokenHash = SecureToken.Hash(token);
        var demoSessionId = await FindDemoSessionIdAsync(userId, ct);
        // Demo users and real users must not reach each other, so both have to share the demo session or have none.
        var list = await context.ShoppingLists
                       .Include(x => x.SharedWith)
                       .FirstOrDefaultAsync(x => x.InviteTokenHash == tokenHash &&
                                                 x.InviteExpiresAt > DateTime.UtcNow &&
                                                 x.Owner.DemoSessionId == demoSessionId, ct)
                   ?? throw new KeyNotFoundException("Invite link is invalid or expired");

        if (list.OwnerId != userId && list.SharedWith.All(x => x.UserId != userId))
        {
            context.SharedLists.Add(new SharedList { ListId = list.Id, UserId = userId });
            await context.SaveChangesAsync(ct);
        }

        return new JoinListResponse { ListId = list.Id };
    }

    public async Task<SharedUserResponse> GetSharedUserList(int ownerId, int listId, CancellationToken ct)
    {
        var listExist = await context.ShoppingLists
            .AnyAsync(x => x.Id == listId && x.OwnerId == ownerId, ct);
        if (!listExist)
            throw new KeyNotFoundException("List not found");

        var sharedUsers = await context.SharedLists
            .Where(x => x.ListId == listId)
            .Select(x => new SharedUser
            {
                Id = x.UserId,
                Name = x.User.Name,
                Email = x.User.Email
            }).ToListAsync(ct);

        return new SharedUserResponse
        {
            listId = listId,
            SharedUsers = sharedUsers
        };
    }

    public async Task ShareListAsync(int ownerId, int listId, SharedListRequest req, CancellationToken ct)
    {
        var listExist = await context.ShoppingLists
            .AnyAsync(x => x.Id == listId && x.OwnerId == ownerId, ct);
        if (!listExist)
            throw new KeyNotFoundException("List not found");

        // Demo users and real users must not reach each other, so both have to share the demo session or have none.
        var ownerDemoSessionId = await FindDemoSessionIdAsync(ownerId, ct);
        var sharedUser = await context.Users.FirstOrDefaultAsync(
            x => x.Email == req.Email && x.DemoSessionId == ownerDemoSessionId, ct);
        if (sharedUser == null)
            throw new KeyNotFoundException("Email not found");

        if (sharedUser.Id == ownerId)
            throw new InvalidOperationException("You cannot share a list with yourself");

        var recordExist = await context.SharedLists.AnyAsync(x => x.ListId == listId && x.UserId == sharedUser.Id, ct);
        if (recordExist)
            throw new InvalidOperationException("List is already shared with this user");

        var newRecord = new SharedList
        {
            UserId = sharedUser.Id,
            ListId = listId
        };

        context.SharedLists.Add(newRecord);
        await context.SaveChangesAsync(ct);
    }

    public async Task UnShareListAsync(int ownerId, int listId, int sharedUserId, CancellationToken ct)
    {
        var record = await context.SharedLists
            .Include(x => x.ShoppingList)
            .FirstOrDefaultAsync(x =>
                x.ListId == listId && x.UserId == sharedUserId && x.ShoppingList.OwnerId == ownerId, ct);

        if (record == null)
            throw new KeyNotFoundException("Shared record not found");

        context.Remove(record);
        // Otherwise the removed person could join again with the same link.
        record.ShoppingList.InviteTokenHash = null;
        record.ShoppingList.InviteExpiresAt = null;
        await context.SaveChangesAsync(ct);
    }

    private Task<Guid?> FindDemoSessionIdAsync(int userId, CancellationToken ct) => context.Users
        .Where(x => x.Id == userId)
        .Select(x => x.DemoSessionId)
        .FirstOrDefaultAsync(ct);
}
