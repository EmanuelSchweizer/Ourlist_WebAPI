using Microsoft.Extensions.Configuration;
using ShoppingList_WebAPI.Data;
using ShoppingList_WebAPI.Services;
using ShoppingList_WebAPI.Services.Demo;
using ShoppingList_WebAPI.Services.Tokens;

namespace ShoppingList_WebAPI.Tests.TestHelpers;

/// <summary>
/// Builds services with their real dependencies.
/// </summary>
public static class TestServices
{
    public static UserService CreateUserService(AppDbContext context, IConfiguration config,
        ISystemUserProvider systemUserProvider)
    {
        var tokenService = new TokenService(context, config);
        var userRemoval = new UserRemovalService(context, systemUserProvider);
        return new UserService(context, tokenService, userRemoval,
            new DemoService(context, tokenService, userRemoval), systemUserProvider);
    }

    // Requires the deleted user placeholder.
    public static DemoService CreateDemoService(AppDbContext context) =>
        new(context,
            new TokenService(context, TestConfiguration.Jwt),
            new UserRemovalService(context, new SystemUserProvider(context)));
}
