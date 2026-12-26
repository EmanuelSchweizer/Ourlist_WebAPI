using Microsoft.EntityFrameworkCore;
using ShoppingList_WebAPI.Data;
using ShoppingList_WebAPI.DTOs.UserDTOs;
using ShoppingList_WebAPI.Models;
using ShoppingList_WebAPI.Services.Tokens;

namespace ShoppingList_WebAPI.Services.Demo;

public class DemoService(AppDbContext context, ITokenService tokenService, IUserRemovalService userRemoval)
    : IDemoService
{
    public const int MaxActiveSessions = 100;
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(2);

    private const string DemoRole = "demoAdmin";

    public async Task<SignInUserResponse> CreateAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        await EnsureCapacityAsync(now, ct);

        var demoUser = DemoAccountFactory.Create(
            await FindRoleAsync(DemoRole, ct), await FindRoleAsync("user", ct), now, now + Lifetime);
        context.Users.Add(demoUser);
        await context.SaveChangesAsync(ct);

        return await tokenService.CreateSignInResponseAsync(demoUser, ct);
    }

    public Task DeleteSessionAsync(Guid sessionId, CancellationToken ct) =>
        RemoveAsync(context.Users.Where(x => x.DemoSessionId == sessionId), ct);

    public Task DeleteExpiredAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        return RemoveAsync(context.Users.Where(x => x.DemoExpiresAt <= now), ct);
    }

    private async Task RemoveAsync(IQueryable<User> demoUsers, CancellationToken ct)
    {
        var userIds = await demoUsers.Select(x => x.Id).ToListAsync(ct);
        if (userIds.Count == 0)
            return;

        await userRemoval.RemoveAsync(userIds, ct);
    }

    private async Task EnsureCapacityAsync(DateTime now, CancellationToken ct)
    {
        var activeSessions = await context.Users
            .CountAsync(x => x.DemoExpiresAt > now && x.Role.Name == DemoRole, ct);

        if (activeSessions >= MaxActiveSessions)
            throw new InvalidOperationException("The demo is busy right now, please try again later");
    }

    private async Task<Role> FindRoleAsync(string name, CancellationToken ct) =>
        await context.Roles.FirstOrDefaultAsync(x => x.Name == name, ct)
        ?? throw new KeyNotFoundException("Role not found");
}
