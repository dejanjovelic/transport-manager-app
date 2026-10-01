using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TransportManager.Api.Domain;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.LocalCommands;
using TransportManager.Api.Services;
using TransportManager.Api.Services.IServices;

namespace TransportManager.Api.Startup;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddTransportManager(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? "Data Source=transport-manager.db;Default Timeout=5";

        services.AddDbContext<AppDbContext>(options =>
            options.UseSqlite(connectionString));

        services
            .AddIdentityCore<ApplicationUser>(options =>
            {
                options.Password.RequiredLength = 8;
                options.Password.RequireUppercase = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireDigit = true;
                options.Password.RequireNonAlphanumeric = true;
                options.User.RequireUniqueEmail = false;
            })
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<AppDbContext>();

        services.AddScoped<IAdministratorBootstrapService, AdministratorBootstrapService>();
        services.AddScoped<BootstrapAdminCommand>();
        services.AddSingleton<SqliteBusyRetryPolicy>();
        services.AddSingleton<ILocalConsole, SystemLocalConsole>();

        return services;
    }

    public static async Task MigrateDatabaseAsync(
        this IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        await services
            .GetRequiredService<AppDbContext>()
            .Database
            .MigrateAsync(cancellationToken);
    }
}
