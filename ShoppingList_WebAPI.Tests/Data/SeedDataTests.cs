using ShoppingList_WebAPI.Data;
using ShoppingList_WebAPI.Tests.TestHelpers;

namespace ShoppingList_WebAPI.Tests.Data;

public class SeedDataTests
{
    [Fact]
    public void Initialize_WhenDatabaseIsEmpty_NamesThePlaceholderInEnglish()
    {
        using var context = TestDbContextFactory.Create();

        SeedData.Initialize(context);

        var placeholder = context.Users.Single(u => u.Email == SeedData.DeletedUserEmail);
        Assert.Equal("Deleted user", placeholder.Name);
    }

    [Fact]
    public void Initialize_WhenPlaceholderHasAnOldName_RenamesIt()
    {
        using var context = TestDbContextFactory.Create();
        SeedData.Initialize(context);
        context.Users.Single(u => u.Email == SeedData.DeletedUserEmail).Name = "Gelöschter Nutzer";
        context.SaveChanges();

        SeedData.Initialize(context);

        var placeholder = context.Users.Single(u => u.Email == SeedData.DeletedUserEmail);
        Assert.Equal("Deleted user", placeholder.Name);
    }
}
