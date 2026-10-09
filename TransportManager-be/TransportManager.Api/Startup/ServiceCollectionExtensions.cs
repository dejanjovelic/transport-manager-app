using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TransportManager.Api.Domain;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Infrastructure.Repositories;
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
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<IdentityRole>()
            .AddSignInManager()
            .AddEntityFrameworkStores<AppDbContext>();

        services
            .AddAuthentication(IdentityConstants.ApplicationScheme)
            .AddIdentityCookies();

        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = "__Host-TransportManager.Auth";
            options.Cookie.HttpOnly = true;
            options.Cookie.Path = "/";
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
            options.SlidingExpiration = false;
            options.Events = new CookieAuthenticationEvents
            {
                // Replacing the events object drops the Identity default, so the
                // security stamp is validated explicitly. A valid ticket is never
                // renewed, preserving its original non-sliding lifetime.
                OnValidatePrincipal = async context =>
                {
                    await SecurityStampValidator.ValidatePrincipalAsync(context);
                    context.ShouldRenew = false;
                },
                OnRedirectToLogin = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return Task.CompletedTask;
                },
                OnRedirectToAccessDenied = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return Task.CompletedTask;
                }
            };
        });

        // Revocation through the security stamp must take effect on the next request.
        services.Configure<SecurityStampValidatorOptions>(options =>
            options.ValidationInterval = TimeSpan.Zero);

        services.AddAntiforgery(options =>
        {
            options.Cookie.Name = "__Host-TransportManager.Antiforgery";
            options.Cookie.HttpOnly = true;
            options.Cookie.Path = "/";
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.HeaderName = "X-CSRF-TOKEN";
        });

        services.AddAuthorizationBuilder()
            .AddPolicy(AuthenticationPolicies.RecognizedSession, policy =>
                policy.RequireAuthenticatedUser())
            .AddPolicy(AuthenticationPolicies.NormalSession, policy =>
            {
                policy.RequireAuthenticatedUser();
                policy.RequireClaim(
                    AuthenticationClaimTypes.RequiresPasswordChange,
                    bool.FalseString);
            })
            .AddPolicy(AuthenticationPolicies.RestrictedSession, policy =>
            {
                policy.RequireAuthenticatedUser();
                policy.RequireClaim(
                    AuthenticationClaimTypes.RequiresPasswordChange,
                    bool.TrueString);
            })
            .SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .RequireClaim(
                    AuthenticationClaimTypes.RequiresPasswordChange,
                    bool.FalseString)
                .Build());

        services.AddControllersWithViews();
        services.AddOpenApi();

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IAdministratorBootstrapService, AdministratorBootstrapService>();
        services.AddScoped<IAuthenticationService, AuthenticationService>();
        services.AddScoped<IUserClaimsPrincipalFactory<ApplicationUser>, AuthenticationClaimsPrincipalFactory>();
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
