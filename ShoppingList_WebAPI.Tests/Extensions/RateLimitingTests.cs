using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ShoppingList_WebAPI.Controllers;
using ShoppingList_WebAPI.Data;
using ShoppingList_WebAPI.Extensions;
using ShoppingList_WebAPI.Middleware;
using ShoppingList_WebAPI.Tests.TestHelpers;

namespace ShoppingList_WebAPI.Tests.Extensions;

/// <summary>
/// Calls the real controllers behind the real limiter. All requests share one address, like the app server's.
/// </summary>
public class RateLimitingTests : IAsyncLifetime
{
    private const int RefreshLimitPerMinute = 300;

    private WebApplication _app = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Configuration.AddConfiguration(TestConfiguration.Jwt);
        var database = Guid.NewGuid().ToString();
        builder.Services.AddDbContext<AppDbContext>(options => options.UseInMemoryDatabase(database));
        builder.Services.AddControllers().AddApplicationPart(typeof(UserController).Assembly);
        builder.Services.AddApplicationServices();
        builder.Services.AddJwtAuthentication(TestConfiguration.Jwt);
        builder.Services.AddCustomRateLimiting();

        _app = builder.Build();
        using (var scope = _app.Services.CreateScope())
            SeedData.Initialize(scope.ServiceProvider.GetRequiredService<AppDbContext>());

        _app.UseMiddleware<GlobalExceptionHandlerMiddleware>();
        _app.UseAuthentication();
        _app.UseAuthorization();
        _app.UseRateLimiter();
        _app.MapControllers();
        await _app.StartAsync();

        var address = _app.Services.GetRequiredService<IServer>().Features
            .Get<IServerAddressesFeature>()!.Addresses.Single();
        _client = new HttpClient { BaseAddress = new Uri(address) };
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
    }

    [Fact]
    public async Task Refresh_WhenManySessionsShareOneAddress_IsNotRejected()
    {
        var statuses = await RefreshAsync(RefreshLimitPerMinute);

        Assert.DoesNotContain(HttpStatusCode.TooManyRequests, statuses);
    }

    [Fact]
    public async Task Refresh_WhenOverTheSharedLimit_IsRejected()
    {
        var statuses = await RefreshAsync(RefreshLimitPerMinute + 1);

        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[^1]);
    }

    [Fact]
    public async Task SignIn_AfterManyRefreshes_StillHasItsOwnBudget()
    {
        await RefreshAsync(20);

        Assert.NotEqual(HttpStatusCode.TooManyRequests, await SignInAsync());
    }

    [Fact]
    public async Task SignIn_WhenCalledTooOften_IsRejected()
    {
        for (var attempt = 0; attempt < 5; attempt++)
            await SignInAsync();

        Assert.Equal(HttpStatusCode.TooManyRequests, await SignInAsync());
    }

    private async Task<List<HttpStatusCode>> RefreshAsync(int times)
    {
        var statuses = new List<HttpStatusCode>();
        for (var call = 0; call < times; call++)
        {
            using var response = await _client.PostAsJsonAsync("/User/refresh", new { refreshToken = "unknown" });
            statuses.Add(response.StatusCode);
        }

        return statuses;
    }

    private async Task<HttpStatusCode> SignInAsync()
    {
        using var response = await _client.PostAsJsonAsync("/User/signIn",
            new { email = "nobody@example.com", password = "Validpassword123." });

        return response.StatusCode;
    }
}
