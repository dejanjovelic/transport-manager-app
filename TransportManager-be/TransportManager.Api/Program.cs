using Serilog;
using TransportManager.Api.LocalCommands;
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
    var commandMode = BootstrapCommandLineParser.Parse(args);

    if (commandMode == BootstrapCommandLineMode.Invalid)
    {
        Log.Warning(
            "Administrator bootstrap rejected with reason {Reason}",
            "InvalidArguments");
        Console.Error.WriteLine(
            "Komanda za kreiranje prvog administratora prihvata samo opciju --bootstrap-admin, bez dodatnih argumenata.");
        return 2;
    }

    var builder = WebApplication.CreateBuilder(
        commandMode == BootstrapCommandLineMode.Bootstrap
            ? []
            : args);

    builder.Host.UseSerilog();
    builder.Services.AddTransportManager(builder.Configuration);

    var app = builder.Build();

    if (commandMode == BootstrapCommandLineMode.Bootstrap)
    {
        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.MigrateDatabaseAsync();

        return await scope.ServiceProvider
            .GetRequiredService<BootstrapAdminCommand>()
            .ExecuteAsync();
    }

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
    app.UseStaticFiles();
    app.UseAuthentication();
    app.UseAuthorization();
    app.MapControllers();
    app.MapFallbackToFile("index.html").AllowAnonymous();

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

public partial class Program;
