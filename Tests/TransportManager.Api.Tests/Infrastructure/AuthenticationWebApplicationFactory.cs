using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.FileProviders;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Startup;

namespace TransportManager.Api.Tests.Infrastructure;

internal sealed class AuthenticationWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly string environment;
    private readonly int busyTimeoutSeconds;
    private readonly IReadOnlyDictionary<string, string?> configurationOverrides;
    private readonly string databasePath;
    private PhysicalFileProvider? webRootFileProvider;

    /// <param name="webRootFiles">
    /// When set, the host serves its web root from a temporary folder owned by this factory,
    /// containing these files (relative path to content), instead of the project's
    /// <c>wwwroot</c>, which exists only after a frontend build.
    /// </param>
    /// <param name="databaseDirectory">
    /// The folder of the database file; the temporary folder when not set. The caller owns it.
    /// </param>
    public AuthenticationWebApplicationFactory(
        string environment = "Development",
        int busyTimeoutSeconds = 5,
        IReadOnlyDictionary<string, string?>? configurationOverrides = null,
        IReadOnlyDictionary<string, string>? webRootFiles = null,
        string? databaseDirectory = null)
    {
        // A test that needs files next to the database passes a directory it owns.
        databasePath = Path.Combine(
            databaseDirectory ?? Path.GetTempPath(),
            $"transport-manager-auth-tests-{Guid.NewGuid():N}.db");
        this.environment = environment;
        this.busyTimeoutSeconds = busyTimeoutSeconds;
        this.configurationOverrides = configurationOverrides ?? new Dictionary<string, string?>();
        TimeProvider = new MutableTimeProvider(
            new DateTimeOffset(2026, 10, 1, 8, 0, 0, TimeSpan.Zero));

        if (webRootFiles is not null)
        {
            WebRootPath = Path.Combine(
                Path.GetTempPath(),
                $"transport-manager-webroot-tests-{Guid.NewGuid():N}");
            foreach (var (relativePath, content) in webRootFiles)
            {
                var path = Path.Combine(WebRootPath, relativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, content);
            }
        }
    }

    public MutableTimeProvider TimeProvider { get; }

    public string DatabasePath => databasePath;

    public string? WebRootPath { get; }

    private string ConnectionString => $"Data Source={databasePath};Default Timeout={busyTimeoutSeconds}";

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
        if (WebRootPath is not null)
        {
            // UseWebRoot is ignored under minimal hosting; the environment is set directly
            // before the pipeline's static file middleware reads it.
            builder.ConfigureServices((context, _) =>
            {
                webRootFileProvider = new PhysicalFileProvider(WebRootPath);
                context.HostingEnvironment.WebRootPath = WebRootPath;
                context.HostingEnvironment.WebRootFileProvider = webRootFileProvider;
            });
        }

        builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(
                new Dictionary<string, string?>(configurationOverrides)
                {
                    ["ConnectionStrings:DefaultConnection"] = ConnectionString
                }));
        builder.ConfigureLogging(logging => logging.AddProvider(LoggerProvider));
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.AddDbContext<AppDbContext>(options => options
                .UseSqlite(ConnectionString)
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
        SqlitePool.Clear(ConnectionString);
        DeleteIfExists(databasePath);
        DeleteIfExists($"{databasePath}-shm");
        DeleteIfExists($"{databasePath}-wal");
        webRootFileProvider?.Dispose();
        if (WebRootPath is not null && Directory.Exists(WebRootPath))
        {
            Directory.Delete(WebRootPath, recursive: true);
        }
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
