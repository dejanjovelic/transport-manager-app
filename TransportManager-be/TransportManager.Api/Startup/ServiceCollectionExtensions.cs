using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using TransportManager.Api.Controllers.ExceptionHandling;
using TransportManager.Api.Domain;
using TransportManager.Api.Domain.IRepositories;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Infrastructure.Repositories;
using TransportManager.Api.LocalCommands;
using TransportManager.Api.Services;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Mappings;
using TransportManager.Api.Services.Models;

namespace TransportManager.Api.Startup;

public static class ServiceCollectionExtensions
{
    public const string AutoMapperLicenseKeySetting = "AutoMapper:LicenseKey";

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

        // Shorter durations are honoured only in Development, for manual verification; every
        // other environment, and a container without a host, uses the confirmed defaults.
        services.AddOptions<SessionLifetimeOptions>()
            .Configure<IServiceProvider>((options, serviceProvider) =>
            {
                if (serviceProvider.GetService<IHostEnvironment>()?.IsDevelopment() == true)
                {
                    serviceProvider
                        .GetRequiredService<IConfiguration>()
                        .GetSection(SessionLifetimeOptions.SectionName)
                        .Bind(options);
                }
            })
            .Validate(
                options => options.IsValid(),
                "SessionLifetime requires 0 < WarningLead < IdleTimeout < AbsoluteLifetime.")
            .ValidateOnStart();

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
            // Sign-in always sets the idle deadline explicitly; the framework never slides it.
            // Only the explicit session activity endpoint renews the idle period.
            options.SlidingExpiration = false;
            options.Events = new CookieAuthenticationEvents
            {
                // Replacing the events object drops the Identity default, so the
                // security stamp is validated explicitly. A valid ticket is never
                // renewed here, preserving its idle and absolute deadlines.
                OnValidatePrincipal = async context =>
                {
                    var now = (context.Options.TimeProvider ?? TimeProvider.System).GetUtcNow();
                    if (!SessionLifetime.IsWithinAbsoluteLifetime(context.Properties, now))
                    {
                        context.RejectPrincipal();
                        return;
                    }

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

        services.AddOptions<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme)
            .Configure<IOptions<SessionLifetimeOptions>>((options, sessionLifetime) =>
                options.ExpireTimeSpan = sessionLifetime.Value.IdleTimeout);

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
            .AddPolicy(AuthenticationPolicies.Administrator, policy =>
                RequireNormalSessionWithSingleRole(policy, UserRoles.Administrator))
            .AddPolicy(AuthenticationPolicies.OperatorOrAdministrator, policy =>
                RequireNormalSessionWithSingleRole(policy, UserRoles.Operator, UserRoles.Administrator))
            .SetFallbackPolicy(new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .RequireClaim(
                    AuthenticationClaimTypes.RequiresPasswordChange,
                    bool.FalseString)
                .Build());

        // The keys of errors in an automatic 400 use the JSON (camelCase) request names.
        services.AddControllersWithViews(options =>
            options.ModelMetadataDetailsProviders.Add(new SystemTextJsonValidationMetadataProvider()));
        services.AddExceptionHandler<ApiExceptionHandler>();
        // Required by UseExceptionHandler() without a path or handler delegate (it throws at
        // startup otherwise). ApiExceptionHandler handles every exception, so no ProblemDetails
        // body is produced by the exception handler itself.
        services.AddProblemDetails();
        services.AddOpenApi();

        services.AddScoped<DatabaseMigrator>();
        services.AddScoped<ProductionSeed>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IAdministratorBootstrapService, AdministratorBootstrapService>();
        services.AddScoped<IAuthenticationService, AuthenticationService>();
        services.AddScoped<IUserManagementService, UserManagementService>();
        services.AddScoped<IUserClaimsPrincipalFactory<ApplicationUser>, AuthenticationClaimsPrincipalFactory>();
        services.AddScoped<IAuditEntryRepository, AuditEntryRepository>();
        services.AddScoped<IDriverRepository, DriverRepository>();
        services.AddScoped<IDriverService, DriverService>();
        services.AddScoped<IVehicleStatusRepository, VehicleStatusRepository>();
        services.AddScoped<IVehicleRepository, VehicleRepository>();
        services.AddScoped<IVehicleService, VehicleService>();
        services.AddScoped<IClientRepository, ClientRepository>();
        services.AddScoped<IClientService, ClientService>();
        services.AddScoped<ICountryRepository, CountryRepository>();
        services.AddScoped<ICountryService, CountryService>();
        services.AddScoped<ICityRepository, CityRepository>();
        services.AddScoped<ICityService, CityService>();
        // The license key comes from configuration (user secrets in development, server
        // configuration outside the publish files in production), never from Git. Without a key
        // AutoMapper still maps and only logs a license warning.
        services.AddAutoMapper(
            options => options.LicenseKey = configuration[AutoMapperLicenseKeySetting],
            typeof(DriverMappingProfile));
        services.AddScoped<IAdministratorRecoveryService, AdministratorRecoveryService>();
        services.AddScoped<BootstrapAdminCommand>();
        services.AddScoped<RecoverAdminCommand>();
        services.AddScoped<ILocalDatabase>(serviceProvider =>
            new LocalSqliteDatabase(connectionString, serviceProvider));
        services.AddSingleton<SqliteBusyRetryPolicy>();
        services.AddSingleton<TemporaryPasswordGenerator>();
        services.AddSingleton<ILocalConsole, SystemLocalConsole>();
        services.AddSingleton<IProcessElevation, ProcessElevation>();
        services.AddSingleton<IProcessIdentity, ProcessIdentity>();
        services.TryAddSingleton(TimeProvider.System);

        return services;
    }

    /// <summary>
    /// Reads only the current principal's claims: a normal session with exactly one role claim,
    /// whose value is one of <paramref name="allowedRoles"/>. An account with several roles fails,
    /// like the single-role rule of <see cref="UserRoles.TryGetSingleRole"/>.
    /// </summary>
    private static void RequireNormalSessionWithSingleRole(
        AuthorizationPolicyBuilder policy,
        params string[] allowedRoles)
    {
        policy.RequireAuthenticatedUser();
        policy.RequireClaim(
            AuthenticationClaimTypes.RequiresPasswordChange,
            bool.FalseString);
        policy.RequireAssertion(context =>
        {
            var roles = context.User.FindAll(ClaimTypes.Role).ToList();
            return roles.Count == 1 && allowedRoles.Contains(roles[0].Value, StringComparer.Ordinal);
        });
    }

    /// <summary>
    /// Runs the migrate-with-backup step and returns the names of the migrations applied.
    /// </summary>
    public static Task<IReadOnlyList<string>> MigrateDatabaseAsync(
        this IServiceProvider services,
        CancellationToken cancellationToken = default) =>
        services.GetRequiredService<DatabaseMigrator>().MigrateAsync(cancellationToken);

    /// <summary>Runs the idempotent production seed; call it after the migrate-with-backup step.</summary>
    public static Task SeedProductionDataAsync(
        this IServiceProvider services,
        CancellationToken cancellationToken = default) =>
        services.GetRequiredService<ProductionSeed>().SeedAsync(cancellationToken);
}
