using Microsoft.EntityFrameworkCore;
using ShoppingList_WebAPI.Data;
using ShoppingList_WebAPI.Models;

namespace ShoppingList_WebAPI.Tests.TestHelpers;

/// <summary>
/// A list with its owner, a user it is shared with and a user without access.
/// </summary>
public record SharedListScenario(User Owner, User Guest, User Stranger, ShoppingList List);

public static class TestData
{
    public static async Task<SharedListScenario> SeedSharedListAsync(this AppDbContext context)
    {
        var role = new Role { Name = "user" };
        var owner = CreateUser("Owner", role);
        var guest = CreateUser("Guest", role);
        var stranger = CreateUser("Stranger", role);
        context.Users.AddRange(owner, guest, stranger);
        await context.SaveChangesAsync();

        var list = await context.AddListAsync(owner, "Groceries");
        context.SharedLists.Add(new SharedList { ListId = list.Id, UserId = guest.Id });
        await context.SaveAndForgetAsync();

        return new SharedListScenario(owner, guest, stranger, list);
    }

    // Requires the "user" role, for example from SeedSharedListAsync.
    public static async Task<User> AddDeletedUserPlaceholderAsync(this AppDbContext context)
    {
        var role = await context.Roles.SingleAsync(x => x.Name == "user");
        var placeholder = CreateUser("Deleted", role);
        placeholder.Email = SeedData.DeletedUserEmail;
        placeholder.Password = "!";
        context.Users.Add(placeholder);
        await context.SaveAndForgetAsync();

        return placeholder;
    }

    // Requires the "user" role, for example from SeedSharedListAsync.
    public static async Task<User> AddUserAsync(this AppDbContext context, string name)
    {
        var role = await context.Roles.SingleAsync(x => x.Name == "user");
        var user = CreateUser(name, role);
        context.Users.Add(user);
        await context.SaveAndForgetAsync();

        return user;
    }

    // Requires the "user" role, for example from SeedSharedListAsync.
    public static async Task<User> AddDemoUserAsync(this AppDbContext context, string name, Guid sessionId,
        DateTime? expiresAt = null)
    {
        var role = await context.Roles.SingleAsync(x => x.Name == "user");
        var user = CreateUser(name, role);
        user.DemoSessionId = sessionId;
        user.DemoExpiresAt = expiresAt ?? DateTime.UtcNow.AddHours(1);
        context.Users.Add(user);
        await context.SaveAndForgetAsync();

        return user;
    }

    public static async Task<ShoppingList> AddListAsync(this AppDbContext context, User owner, string name)
    {
        var list = new ShoppingList
        {
            Name = name,
            OwnerId = owner.Id,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        context.ShoppingLists.Add(list);
        await context.SaveChangesAsync();

        return list;
    }

    public static async Task<ListItem> AddItemAsync(this AppDbContext context, ShoppingList list, User creator,
        User? boughtBy = null)
    {
        var item = new ListItem
        {
            Name = "Milk",
            ListId = list.Id,
            CreatedByUserId = creator.Id,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            Bought = boughtBy != null,
            BoughtByUserId = boughtBy?.Id,
            BoughtAt = boughtBy == null ? null : DateTime.UtcNow.AddDays(-1)
        };
        context.ListItems.Add(item);
        await context.SaveAndForgetAsync();

        return item;
    }

    // Clearing the tracker makes the service under test load its data itself,
    // so a missing Include is not hidden by already tracked entities.
    private static async Task SaveAndForgetAsync(this AppDbContext context)
    {
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
    }

    private static User CreateUser(string name, Role role) => new()
    {
        Name = name,
        Email = $"{name.ToLowerInvariant()}@example.com",
        Password = string.Empty,
        RoleId = role.Id,
        Role = role
    };
}
