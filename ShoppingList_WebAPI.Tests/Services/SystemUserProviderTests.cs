using ShoppingList_WebAPI.Data;
using ShoppingList_WebAPI.Services;
using ShoppingList_WebAPI.Tests.TestHelpers;

namespace ShoppingList_WebAPI.Tests.Services;

public class SystemUserProviderTests
{
    private readonly AppDbContext _context = TestDbContextFactory.Create();

    [Fact]
    public async Task DeletedUserId_WhenPlaceholderExists_ReturnsItsId()
    {
        await _context.SeedSharedListAsync();
        var placeholder = await _context.AddDeletedUserPlaceholderAsync();

        var provider = new SystemUserProvider(_context);

        Assert.Equal(placeholder.Id, provider.DeletedUserId);
    }

    [Fact]
    public void DeletedUserId_WhenPlaceholderMissing_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => new SystemUserProvider(_context));
    }
}
