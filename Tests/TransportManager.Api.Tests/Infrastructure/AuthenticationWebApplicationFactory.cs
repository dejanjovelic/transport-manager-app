using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Startup;

namespace TransportManager.Api.Tests.Infrastructure;

internal sealed class AuthenticationWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly string environment;
    private readonly int busyTimeoutSeconds;
    private readonly IReadOnlyDictionary<string, string?> configurationOverrides;
    private readonly string databasePath = Path.Combine(
        Path.GetTempPath(),
        $"transport-manager-auth-tests-{Guid.NewGuid():N}.db");

    public AuthenticationWebApplicationFactory(
        string environment = "Development",
        int busyTimeoutSeconds = 5,
        IReadOnlyDictionary<string, string?>? configurationOverrides = null)
    {
        this.environment = environment;
        this.busyTimeoutSeconds = busyTimeoutSeconds;
        this.configurationOverrides = configurationOverrides ?? new Dictionary<string, string?>();
        TimeProvider = new MutableTimeProvider(
            new DateTimeOffset(2026, 10, 1, 8, 0, 0, TimeSpan.Zero));
    }

    public MutableTimeProvider TimeProvider { get; }

    public string DatabasePath => databasePath;

    public ListLoggerProvider LoggerProvider { get; } = new();

    public SerializableTransactionBarrier TransactionBarrier { get; } = new();

    public HttpClient CreateHttpsClient() => CreateClient(
        new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true
        });

    public async Task InitializeDatabaseAsync()
    {
        _ = Server;
        await using var scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.MigrateDatabaseAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(
                new Dictionary<string, string?>(configurationOverrides)
                {
                    ["ConnectionStrings:DefaultConnection"] =
                        $"Data Source={databasePath};Default Timeout={busyTimeoutSeconds}"
                }));
        builder.ConfigureLogging(logging => logging.AddProvider(LoggerProvider));
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.AddDbContext<AppDbContext>(options => options
                .UseSqlite($"Data Source={databasePath};Default Timeout={busyTimeoutSeconds}")
                .AddInterceptors(TransactionBarrier));
            // Program uses Serilog, whose logger factory bypasses registered providers;
            // tests route all application logs to the inspectable provider instead.
            services.RemoveAll<ILoggerFactory>();
            services.AddSingleton<ILoggerFactory>(_ =>
                LoggerFactory.Create(logging => logging
                    .SetMinimumLevel(LogLevel.Trace)
                    .AddProvider(LoggerProvider)));
            services.AddSingleton<IPostConfigureOptions<CookieAuthenticationOptions>>(
                new CookieTimeProviderPostConfigure(TimeProvider));
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        SqliteConnection.ClearAllPools();
        DeleteIfExists(databasePath);
        DeleteIfExists($"{databasePath}-shm");
        DeleteIfExists($"{databasePath}-wal");
    }

    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private sealed class CookieTimeProviderPostConfigure(MutableTimeProvider timeProvider)
        : IPostConfigureOptions<CookieAuthenticationOptions>
    {
        public void PostConfigure(string? name, CookieAuthenticationOptions options)
        {
            if (name == IdentityConstants.ApplicationScheme)
            {
                options.TimeProvider = timeProvider;
            }
        }
    }
}
