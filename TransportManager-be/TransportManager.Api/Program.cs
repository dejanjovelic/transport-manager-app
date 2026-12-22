using Serilog;
using TransportManager.Api.Controllers.ResponseCaching;
using TransportManager.Api.LocalCommands;
using TransportManager.Api.LocalCommands.Models;
using TransportManager.Api.Startup;

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .WriteTo.Console()
    .WriteTo.File(
        Path.Combine(AppContext.BaseDirectory, "Logs", "log-.txt"),
        rollingInterval: RollingInterval.Day)
    .CreateLogger();

try
{
    // Validated before the host is built: a rejected command line starts nothing.
    var commandLine = BootstrapCommandLineParser.ParseDetailed(args);
    var commandMode = commandLine.Mode;

    if (commandMode == BootstrapCommandLineMode.Invalid)
    {
        // The argument text is never logged: an operator may have typed a password.
        Log.Warning(
            "Command-line arguments rejected with reason {Reason}",
            commandLine.Rejection);
        Console.Error.WriteLine(BootstrapCommandLineParser.DescribeRejection(commandLine));
        return 2;
    }

    var builder = WebApplication.CreateBuilder(
        commandMode is BootstrapCommandLineMode.Bootstrap or BootstrapCommandLineMode.RecoverAdmin
            ? []
            : args);

    builder.Host.UseSerilog();
    builder.Services.AddTransportManager(builder.Configuration);

    var app = builder.Build();

    if (commandMode == BootstrapCommandLineMode.Bootstrap)
    {
        await using var scope = app.Services.CreateAsyncScope();
        if (!await TryPrepareDatabaseAsync(scope.ServiceProvider, "the administrator bootstrap was not run"))
        {
            return 1;
        }

        return await scope.ServiceProvider
            .GetRequiredService<BootstrapAdminCommand>()
            .ExecuteAsync();
    }

    if (commandMode == BootstrapCommandLineMode.RecoverAdmin)
    {
        // The command checks elevation before it touches the console or the database.
        await using var scope = app.Services.CreateAsyncScope();
        return await scope.ServiceProvider
            .GetRequiredService<RecoverAdminCommand>()
            .ExecuteAsync();
    }

    // The schema is brought up to date, with a pre-migration backup, and the production seed
    // has run before any request.
    // Build-time OpenAPI generation runs this entry point too; a build never touches a database.
    var isBuildTimeDocumentGeneration =
        System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";
    if (!isBuildTimeDocumentGeneration)
    {
        await using var migrationScope = app.Services.CreateAsyncScope();
        if (!await TryPrepareDatabaseAsync(migrationScope.ServiceProvider, "the server was not started"))
        {
            return 1;
        }
    }

    app.UseMiddleware<ApiNoStoreMiddleware>();
    // ApiExceptionHandler turns any exception into an ApiErrorDto; no-store above still applies.
    app.UseExceptionHandler();

    if (app.Environment.IsDevelopment())
    {
        app.MapOpenApi().AllowAnonymous();
    }
    else
    {
        app.MapGet("/openapi/{**path}", () => Results.NotFound())
            .AllowAnonymous()
            .ExcludeFromDescription();
    }

    app.UseDefaultFiles();
    app.UseStaticFiles(FrontendFileCaching.CreateStaticFileOptions());
    app.UseAuthentication();
    app.UseAuthorization();
    app.MapControllers();
    // An unknown /api path, or an unsupported method on a known one, is an empty 404 for every
    // caller; only paths outside /api fall back to the frontend.
    app.MapFallback("/api/{**path}", () => Results.NotFound())
        .AllowAnonymous()
        .ExcludeFromDescription();
    app.MapFallbackToFile("index.html", FrontendFileCaching.CreateStaticFileOptions()).AllowAnonymous();

    await app.RunAsync();
    return 0;
}
catch (HostAbortedException)
{
    throw;
}
catch (Exception exception)
{
    Log.Fatal(exception, "TransportManager terminated unexpectedly");
    return 1;
}
finally
{
    await Log.CloseAndFlushAsync();
}

// Migrate with backup, then seed; any failure stops the caller before an account is touched.
static async Task<bool> TryPrepareDatabaseAsync(IServiceProvider services, string consequence)
{
    try
    {
        await services.MigrateDatabaseAsync();
    }
    catch (Exception exception)
    {
        Log.Error(exception, "Database migration failed; {Consequence}", consequence);
        return false;
    }

    try
    {
        await services.SeedProductionDataAsync();
        return true;
    }
    catch (Exception exception)
    {
        Log.Error(exception, "Production seed failed; {Consequence}", consequence);
        return false;
    }
}

public partial class Program;
