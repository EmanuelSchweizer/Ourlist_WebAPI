using Microsoft.EntityFrameworkCore;
using ShoppingList_WebAPI.Data;
using ShoppingList_WebAPI.DTOs.UserDTOs;
using ShoppingList_WebAPI.Models;
using ShoppingList_WebAPI.Services.Demo;
using ShoppingList_WebAPI.Tests.TestHelpers;

namespace ShoppingList_WebAPI.Tests.Services;

public class DemoServiceTests : IAsyncLifetime
{
    private readonly AppDbContext _context = TestDbContextFactory.Create();
    private SharedListScenario _scenario = null!;
    private DemoService _service = null!;

    public async Task InitializeAsync()
    {
        _scenario = await _context.SeedSharedListAsync();
        await _context.AddDeletedUserPlaceholderAsync();
        _context.Roles.Add(new Role { Name = "demoAdmin" });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
        _service = TestServices.CreateDemoService(_context);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task CreateAsync_ReturnsDemoAdminWithTokens()
    {
        var result = await CreateAsync();

        Assert.Equal("demoAdmin", result.User.RoleName);
        Assert.NotEmpty(result.Token);
        Assert.NotEmpty(result.RefreshToken);
        var user = await FindUserAsync(result.User.Id);
        Assert.NotNull(user.DemoSessionId);
        Assert.Equal(user.DemoExpiresAt, result.DemoExpiresAt);
        AssertCloseTo(DateTime.UtcNow + DemoService.Lifetime, user.DemoExpiresAt!.Value);
    }

    [Fact]
    public async Task CreateAsync_WhenCalledTwice_CreatesSeparateDemoUsers()
    {
        var first = await CreateAsync();
        var second = await CreateAsync();

        Assert.NotEqual(first.User.Id, second.User.Id);
        Assert.NotEqual(first.User.Email, second.User.Email);
        Assert.NotEqual((await FindUserAsync(first.User.Id)).DemoSessionId,
            (await FindUserAsync(second.User.Id)).DemoSessionId);
    }

    [Fact]
    public async Task CreateAsync_SharesSeveralListsWithTemporaryBuddies()
    {
        var result = await CreateAsync();

        var demoUser = await FindUserAsync(result.User.Id);
        var buddies = await _context.Users
            .Where(x => x.DemoSessionId == demoUser.DemoSessionId && x.Id != demoUser.Id)
            .ToListAsync();
        Assert.True(buddies.Count >= 2);
        Assert.All(buddies, buddy => Assert.Equal(demoUser.DemoExpiresAt, buddy.DemoExpiresAt));
        var lists = await ListsOfAsync(demoUser.Id);
        Assert.True(lists.Count >= 3);
        Assert.Contains(lists, list => list.SharedWith.Count > 0);
        var buddyIds = buddies.Select(x => x.Id).ToHashSet();
        Assert.All(lists.SelectMany(x => x.SharedWith), share => Assert.Contains(share.UserId, buddyIds));
    }

    [Fact]
    public async Task CreateAsync_FillsListsWithOpenAndRecentlyBoughtItems()
    {
        var result = await CreateAsync();

        var lists = await ListsOfAsync(result.User.Id);
        Assert.All(lists, list => Assert.Contains(list.Items, item => !item.Bought));
        // The app hides bought items after 30 minutes.
        Assert.Contains(lists.SelectMany(x => x.Items),
            item => item.BoughtAt > DateTime.UtcNow.AddMinutes(-30));
    }

    [Fact]
    public async Task CreateAsync_AddsPurchaseHistoryForStatisticsAndSuggestions()
    {
        var result = await CreateAsync();

        var items = (await ListsOfAsync(result.User.Id)).SelectMany(x => x.Items).ToList();
        var bought = items.Where(x => x.Bought).ToList();
        Assert.Contains(bought, item => item.BoughtAt < DateTime.UtcNow.AddMonths(-10));
        var purchaseMonths = bought.Select(x => (x.BoughtAt!.Value.Year, x.BoughtAt!.Value.Month)).Distinct();
        Assert.True(purchaseMonths.Count() >= 12);
        Assert.True(bought.Select(x => x.BoughtByUserId).Distinct().Count() >= 3);
        Assert.Contains(items.GroupBy(x => x.Name), sameName => sameName.Count() >= 10);
        Assert.All(items, item => Assert.True(item.CreatedAt <= DateTime.UtcNow));
        Assert.All(bought, item =>
        {
            Assert.NotNull(item.BoughtByUserId);
            Assert.InRange(item.BoughtAt!.Value, item.CreatedAt, DateTime.UtcNow);
        });
    }

    [Fact]
    public async Task CreateAsync_TokensDoNotOutliveTheDemo()
    {
        var result = await CreateAsync();

        var refreshToken = await _context.RefreshTokens.SingleAsync(x => x.UserId == result.User.Id);
        Assert.Equal(result.DemoExpiresAt, refreshToken.ExpiresAt);
    }

    [Fact]
    public async Task CreateAsync_WhenTooManyActiveDemos_Throws()
    {
        await AddDemoAdminsAsync(DemoService.MaxActiveSessions, DateTime.UtcNow.AddHours(1));

        await Assert.ThrowsAsync<InvalidOperationException>(CreateAsync);
    }

    [Fact]
    public async Task CreateAsync_WhenOtherDemosExpired_CreatesDemo()
    {
        await AddDemoAdminsAsync(DemoService.MaxActiveSessions, DateTime.UtcNow.AddMinutes(-1));

        var result = await CreateAsync();

        Assert.Equal("demoAdmin", result.User.RoleName);
    }

    [Fact]
    public async Task DeleteSessionAsync_RemovesOnlyThatDemo()
    {
        var removed = await CreateAsync();
        var kept = await CreateAsync();
        var keptSession = (await FindUserAsync(kept.User.Id)).DemoSessionId;

        await _service.DeleteSessionAsync((await FindUserAsync(removed.User.Id)).DemoSessionId!.Value,
            CancellationToken.None);

        await AssertOnlyDemoSessionLeftAsync(keptSession!.Value);
    }

    [Fact]
    public async Task DeleteExpiredAsync_RemovesExpiredDemosAndKeepsEverythingElse()
    {
        var expired = await CreateAsync();
        var active = await CreateAsync();
        var activeSession = (await FindUserAsync(active.User.Id)).DemoSessionId;
        await ExpireAsync((await FindUserAsync(expired.User.Id)).DemoSessionId!.Value);

        await _service.DeleteExpiredAsync(CancellationToken.None);

        await AssertOnlyDemoSessionLeftAsync(activeSession!.Value);
    }

    private Task<SignInUserResponse> CreateAsync() => _service.CreateAsync(CancellationToken.None);

    private Task<User> FindUserAsync(int id) => _context.Users.AsNoTracking().SingleAsync(x => x.Id == id);

    private Task<List<ShoppingList>> ListsOfAsync(int ownerId) => _context.ShoppingLists
        .AsNoTracking()
        .Include(x => x.Items)
        .Include(x => x.SharedWith)
        .Where(x => x.OwnerId == ownerId)
        .ToListAsync();

    // The users and the list from the scenario have no demo session and must always survive.
    private async Task AssertOnlyDemoSessionLeftAsync(Guid sessionId)
    {
        var users = await _context.Users.AsNoTracking().ToListAsync();
        Assert.All(users.Where(x => x.DemoSessionId != null), x => Assert.Equal(sessionId, x.DemoSessionId));
        Assert.Contains(users, x => x.DemoSessionId == sessionId);
        Assert.Contains(users, x => x.Id == _scenario.Owner.Id);
        Assert.Contains(users, x => x.Id == _scenario.Guest.Id);
        Assert.Contains(users, x => x.Email == SeedData.DeletedUserEmail);

        var userIds = users.Select(x => x.Id).ToHashSet();
        var lists = await _context.ShoppingLists.AsNoTracking().ToListAsync();
        Assert.Contains(lists, x => x.Id == _scenario.List.Id);
        Assert.All(lists, x => Assert.Contains(x.OwnerId, userIds));
        var listIds = lists.Select(x => x.Id).ToHashSet();
        Assert.All(await _context.ListItems.AsNoTracking().ToListAsync(), x => Assert.Contains(x.ListId, listIds));
        Assert.All(await _context.SharedLists.AsNoTracking().ToListAsync(), x => Assert.Contains(x.ListId, listIds));
        Assert.All(await _context.RefreshTokens.AsNoTracking().ToListAsync(),
            x => Assert.Contains(x.UserId, userIds));
    }

    private async Task ExpireAsync(Guid sessionId)
    {
        var users = await _context.Users.Where(x => x.DemoSessionId == sessionId).ToListAsync();
        users.ForEach(x => x.DemoExpiresAt = DateTime.UtcNow.AddMinutes(-1));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
    }

    private async Task AddDemoAdminsAsync(int count, DateTime expiresAt)
    {
        var role = await _context.Roles.SingleAsync(x => x.Name == "demoAdmin");
        _context.Users.AddRange(Enumerable.Range(0, count).Select(index => new User
        {
            Name = "Demo",
            Email = $"demo{index}@example.com",
            Password = "!",
            RoleId = role.Id,
            DemoSessionId = Guid.NewGuid(),
            DemoExpiresAt = expiresAt
        }));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
    }

    private static void AssertCloseTo(DateTime expected, DateTime actual) =>
        Assert.InRange(actual, expected.AddMinutes(-1), expected.AddMinutes(1));
}
