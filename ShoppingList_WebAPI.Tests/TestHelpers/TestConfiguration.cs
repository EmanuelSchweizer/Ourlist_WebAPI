using Microsoft.Extensions.Configuration;

namespace ShoppingList_WebAPI.Tests.TestHelpers;

public static class TestConfiguration
{
    public static IConfiguration Jwt { get; } = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Secret"] = "ein-langer-geheimer-testschluessel-mit-mindestens-32-zeichen",
            ["Jwt:Issuer"] = "test",
            ["Jwt:Audience"] = "test"
        })
        .Build();
}
