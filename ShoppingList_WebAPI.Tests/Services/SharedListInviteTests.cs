using Microsoft.EntityFrameworkCore;
using ShoppingList_WebAPI.Data;
using ShoppingList_WebAPI.DTOs.SharedListDTOs;
using ShoppingList_WebAPI.Models;
using ShoppingList_WebAPI.Services.SharedLists;
using ShoppingList_WebAPI.Tests.TestHelpers;

namespace ShoppingList_WebAPI.Tests.Services;

public class SharedListInviteTests : IAsyncLifetime
{
    private readonly AppDbContext _context = TestDbContextFactory.Create();
    private SharedListScenario _scenario = null!;
    private SharedListService _service = null!;

    public async Task InitializeAsync()
    {
        _scenario = await _context.SeedSharedListAsync();
        _service = new SharedListService(_context);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task CreateInviteAsync_WhenOwner_ReturnsLinkValidForSevenDays()
    {
        var invite = await CreateInviteAsync();

        Assert.Matches("^[A-Za-z0-9_-]{40,}$", invite.Token);
        var expected = DateTime.UtcNow.AddDays(7);
        Assert.InRange(invite.ExpiresAt, expected.AddMinutes(-1), expected.AddMinutes(1));
        var list = await _context.ShoppingLists.AsNoTracking().SingleAsync();
        Assert.NotNull(list.InviteTokenHash);
        Assert.NotEqual(invite.Token, list.InviteTokenHash);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateInviteAsync_WhenNotOwner_Throws(bool isGuest)
    {
        var userId = isGuest ? _scenario.Guest.Id : _scenario.Stranger.Id;

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _service.CreateInviteAsync(userId, _scenario.List.Id, CancellationToken.None));
    }

    [Fact]
    public async Task JoinAsync_WithValidLink_AddsUserAndReturnsList()
    {
        var invite = await CreateInviteAsync();

        var result = await JoinAsync(_scenario.Stranger.Id, invite.Token);

        Assert.Equal(_scenario.List.Id, result.ListId);
        Assert.True(await IsSharedWithAsync(_scenario.Stranger.Id));
    }

    [Fact]
    public async Task JoinAsync_WhenUsedBySeveralPeople_AddsEveryOne()
    {
        var invite = await CreateInviteAsync();
        var other = await _context.AddUserAsync("Other");

        await JoinAsync(_scenario.Stranger.Id, invite.Token);
        await JoinAsync(other.Id, invite.Token);

        Assert.Equal(3, await _context.SharedLists.CountAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task JoinAsync_WhenAlreadyInTheList_ReturnsItWithoutAddingAgain(bool isOwner)
    {
        var invite = await CreateInviteAsync();
        var userId = isOwner ? _scenario.Owner.Id : _scenario.Guest.Id;

        var result = await JoinAsync(userId, invite.Token);

        Assert.Equal(_scenario.List.Id, result.ListId);
        Assert.Single(_context.SharedLists);
    }

    [Fact]
    public async Task JoinAsync_WhenTokenUnknown_Throws()
    {
        await CreateInviteAsync();

        await AssertInvalidLinkAsync(_scenario.Stranger.Id, "unknown");
    }

    [Fact]
    public async Task JoinAsync_WhenLinkExpired_Throws()
    {
        var invite = await CreateInviteAsync();
        var list = await _context.ShoppingLists.SingleAsync();
        list.InviteExpiresAt = DateTime.UtcNow.AddMinutes(-1);
        await _context.SaveChangesAsync();

        await AssertInvalidLinkAsync(_scenario.Stranger.Id, invite.Token);
    }

    [Fact]
    public async Task JoinAsync_WhenNewerLinkExists_RejectsTheOldOne()
    {
        var old = await CreateInviteAsync();
        await CreateInviteAsync();

        await AssertInvalidLinkAsync(_scenario.Stranger.Id, old.Token);
    }

    [Fact]
    public async Task JoinAsync_AfterAParticipantWasRemoved_RejectsTheOldLink()
    {
        var invite = await CreateInviteAsync();

        await _service.UnShareListAsync(_scenario.Owner.Id, _scenario.List.Id, _scenario.Guest.Id,
            CancellationToken.None);

        await AssertInvalidLinkAsync(_scenario.Guest.Id, invite.Token);
    }

    [Fact]
    public async Task JoinAsync_WhenDemoUserUsesARealLink_Throws()
    {
        var invite = await CreateInviteAsync();
        var demoUser = await _context.AddDemoUserAsync("Demo", Guid.NewGuid());

        await AssertInvalidLinkAsync(demoUser.Id, invite.Token);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task JoinAsync_WithADemoLink_OnlyWorksWithinTheSameDemo(bool isSameDemo)
    {
        var sessionId = Guid.NewGuid();
        var demoOwner = await _context.AddDemoUserAsync("Demo", sessionId);
        var demoList = await _context.AddListAsync(demoOwner, "Demo list");
        var joining = isSameDemo
            ? await _context.AddDemoUserAsync("Buddy", sessionId)
            : _scenario.Stranger;
        var invite = await _service.CreateInviteAsync(demoOwner.Id, demoList.Id, CancellationToken.None);

        if (isSameDemo)
            Assert.Equal(demoList.Id, (await JoinAsync(joining.Id, invite.Token)).ListId);
        else
            await AssertInvalidLinkAsync(joining.Id, invite.Token);
    }

    private Task<InviteLinkResponse> CreateInviteAsync() =>
        _service.CreateInviteAsync(_scenario.Owner.Id, _scenario.List.Id, CancellationToken.None);

    private Task<JoinListResponse> JoinAsync(int userId, string token) =>
        _service.JoinAsync(userId, token, CancellationToken.None);

    private Task<bool> IsSharedWithAsync(int userId) =>
        _context.SharedLists.AnyAsync(x => x.ListId == _scenario.List.Id && x.UserId == userId);

    private async Task AssertInvalidLinkAsync(int userId, string token)
    {
        var sharesBefore = await _context.SharedLists.CountAsync();

        var ex = await Assert.ThrowsAsync<KeyNotFoundException>(() => JoinAsync(userId, token));

        Assert.Equal("Invite link is invalid or expired", ex.Message);
        Assert.Equal(sharesBefore, await _context.SharedLists.CountAsync());
    }
}
