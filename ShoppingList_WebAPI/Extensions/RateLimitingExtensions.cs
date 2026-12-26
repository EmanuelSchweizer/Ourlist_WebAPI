using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace ShoppingList_WebAPI.Extensions;

public static class RateLimitingExtensions
{
    public const string RefreshPolicy = "refresh";

    public static IServiceCollection AddCustomRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            {
                // Refreshing has its own policy and must not use up the anonymous budget below.
                var policy = context.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName;
                if (policy == RefreshPolicy)
                    return RateLimitPartition.GetNoLimiter(RefreshPolicy);

                var isAuthenticated = context.User.Identity?.IsAuthenticated ?? false;

                if (isAuthenticated)
                {
                    var userId = context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? "unknown";
                    return RateLimitPartition.GetFixedWindowLimiter(
                        partitionKey: $"user:{userId}",
                        factory: _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 100,
                            Window = TimeSpan.FromMinutes(1)
                        });
                }

                var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                return RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: $"anon:{ip}",
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 5,
                        Window = TimeSpan.FromMinutes(1)
                    });
            });

            // One bucket for everybody: all demo requests arrive from the app server's address.
            options.AddPolicy("demo", _ =>
                RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: "demo",
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 30,
                        Window = TimeSpan.FromHours(1)
                    }));

            // One bucket for everybody: every session refreshes through the app server's address,
            // and a refresh token can't be guessed, so this only has to stop floods.
            options.AddPolicy(RefreshPolicy, _ =>
                RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: RefreshPolicy,
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 300,
                        Window = TimeSpan.FromMinutes(1)
                    }));

            options.AddPolicy("strict", context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 5,
                        Window = TimeSpan.FromMinutes(15)
                    }));
        });

        return services;
    }
}