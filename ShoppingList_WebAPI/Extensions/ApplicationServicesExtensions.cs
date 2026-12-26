using ShoppingList_WebAPI.Services;
using ShoppingList_WebAPI.Services.Demo;
using ShoppingList_WebAPI.Services.ListItems;
using ShoppingList_WebAPI.Services.Roles;
using ShoppingList_WebAPI.Services.SharedLists;
using ShoppingList_WebAPI.Services.Tokens;

namespace ShoppingList_WebAPI.Extensions;

public static class ApplicationServicesExtensions
{
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        services.AddScoped<ISystemUserProvider, SystemUserProvider>();
        services.AddScoped<ITokenService, TokenService>();
        services.AddScoped<IUserRemovalService, UserRemovalService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<IDemoService, DemoService>();
        services.AddHostedService<DemoCleanupService>();
        services.AddScoped<IShoppingListService, ShoppingListService>();
        services.AddScoped<IListItemsService, ListItemsService>();
        services.AddScoped<ISharedListService, SharedListService>();
        services.AddScoped<IRolesService, RolesService>();

        return services;
    }

    public static IServiceCollection AddSignalRWithCors(this IServiceCollection services, IConfiguration configuration)
    {
        var allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>();
        if (allowedOrigins is not { Length: > 0 })
            allowedOrigins = ["http://localhost:3000"];

        services.AddSignalR();
        services.AddCors(options =>
        {
            options.AddPolicy("SignalRPolicy", policy =>
                policy.WithOrigins(allowedOrigins)
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials());
        });

        return services;
    }
}
