using ShoppingList_WebAPI.Models;

namespace ShoppingList_WebAPI.Services.Demo;

// Builds a demo user with temporary buddies, shared lists and a year of purchases.
public static class DemoAccountFactory
{
    private const int HistoryDays = 365;

    private record Staple(string Name, int EveryDays);

    private record ListTemplate(string Name, int[] Buddies, Staple[] History, string[] Open, string[] JustBought);

    private static readonly string[] BuddyNames = ["Anna", "Jonas"];

    private static readonly ListTemplate[] Templates =
    [
        new("Weekly groceries", [0, 1],
            [
                new("Milk", 5), new("Bread", 4), new("Eggs", 8), new("Bananas", 6), new("Coffee", 14),
                new("Butter", 12), new("Cheese", 10), new("Apples", 9), new("Tomatoes", 7), new("Pasta", 16)
            ],
            ["Avocados", "Olive oil", "Oat milk", "Spinach"],
            ["Yoghurt", "Bread"]),
        new("Flat share", [1],
            [
                new("Toilet paper", 18), new("Dish soap", 30), new("Laundry detergent", 35),
                new("Trash bags", 28), new("Sponges", 45)
            ],
            ["Light bulbs", "Batteries"],
            ["Paper towels"]),
        new("Weekend BBQ", [0],
            [
                new("Sausages", 21), new("Burger buns", 24), new("Lemonade", 14), new("Charcoal", 40),
                new("Ketchup", 60)
            ],
            ["Corn on the cob", "Marshmallows"],
            ["Ice cubes"])
    ];

    public static User Create(Role demoAdminRole, Role buddyRole, DateTime now, DateTime expiresAt)
    {
        var sessionId = Guid.NewGuid();
        var owner = CreateUser("Demo User", "demo", demoAdminRole, sessionId, expiresAt);
        var buddies = BuddyNames
            .Select(name => CreateUser(name, name.ToLowerInvariant(), buddyRole, sessionId, expiresAt))
            .ToArray();
        owner.OwnedLists = Templates.Select(template => CreateList(template, owner, buddies, now)).ToList();

        return owner;
    }

    // Demo users never sign in with a password, so the hash is deliberately unusable.
    private static User CreateUser(string name, string mailbox, Role role, Guid sessionId, DateTime expiresAt) => new()
    {
        Name = name,
        Email = $"{mailbox}-{sessionId.ToString("N")[..12]}@ourlist.demo",
        Password = "!",
        RoleId = role.Id,
        Role = role,
        DemoSessionId = sessionId,
        DemoExpiresAt = expiresAt
    };

    private static ShoppingList CreateList(ListTemplate template, User owner, User[] buddies, DateTime now)
    {
        var guests = template.Buddies.Select(index => buddies[index]).ToArray();
        User[] members = [owner, .. guests];

        return new ShoppingList
        {
            Name = template.Name,
            OwnerId = owner.Id,
            CreatedAt = now.AddDays(-HistoryDays),
            UpdatedAt = now,
            SharedWith = guests.Select(guest => new SharedList { User = guest }).ToList(),
            Items =
            [
                .. template.History.SelectMany(staple => CreateHistory(staple, members, now)),
                .. template.JustBought.Select(name =>
                    CreateBoughtItem(name, members, now.AddMinutes(-Random.Shared.Next(2, 20)))),
                .. template.Open.Select(name =>
                    CreateItem(name, PickOne(members), now.AddMinutes(-Random.Shared.Next(10, 3000))))
            ]
        };
    }

    private static IEnumerable<ListItem> CreateHistory(Staple staple, User[] members, DateTime now)
    {
        for (var daysAgo = HistoryDays; daysAgo > 1; daysAgo -= NextInterval(staple))
        {
            var boughtAt = now.Date.AddDays(-daysAgo).AddHours(Random.Shared.Next(8, 20))
                .AddMinutes(Random.Shared.Next(60));
            yield return CreateBoughtItem(staple.Name, members, MaybeMoveToSaturday(boughtAt));
        }
    }

    private static int NextInterval(Staple staple) =>
        staple.EveryDays + Random.Shared.Next(-staple.EveryDays / 4, staple.EveryDays / 4 + 1);

    // Gives the weekday chart a visible shopping day.
    private static DateTime MaybeMoveToSaturday(DateTime date) =>
        Random.Shared.Next(3) == 0 ? date.AddDays(-(((int)date.DayOfWeek + 1) % 7)) : date;

    private static ListItem CreateBoughtItem(string name, User[] members, DateTime boughtAt)
    {
        var item = CreateItem(name, PickOne(members), boughtAt.AddHours(-Random.Shared.Next(2, 72)));
        item.Bought = true;
        item.BoughtByUser = PickOne(members);
        item.BoughtAt = boughtAt;
        item.UpdatedAt = boughtAt;

        return item;
    }

    private static ListItem CreateItem(string name, User creator, DateTime createdAt) => new()
    {
        Name = name,
        CreatedByUserId = creator.Id,
        CreatedByUser = creator,
        CreatedAt = createdAt,
        UpdatedAt = createdAt
    };

    // The owner comes first and is picked most often.
    private static User PickOne(User[] members) =>
        members[Math.Max(0, Random.Shared.Next(-1, members.Length))];
}
