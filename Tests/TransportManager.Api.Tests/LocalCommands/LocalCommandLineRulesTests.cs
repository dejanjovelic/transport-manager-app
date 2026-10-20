using System.Text.Json;
using TransportManager.Api.LocalCommands;
using TransportManager.Api.LocalCommands.Models;

namespace TransportManager.Api.Tests.LocalCommands;

public sealed class LocalCommandLineRulesTests
{
    [Theory]
    [InlineData(CommandLineRejection.MistypedLocalCommand, "--bootstrap-admn")]
    [InlineData(CommandLineRejection.MistypedLocalCommand, "--recover-admn")]
    [InlineData(CommandLineRejection.MistypedLocalCommand, "--bootstrap-admn", "foo")]
    [InlineData(CommandLineRejection.MistypedLocalCommand, "--recover-admn=x")]
    [InlineData(CommandLineRejection.MistypedLocalCommand, "--BOOTSTRAP-ADMN")]
    [InlineData(CommandLineRejection.MistypedLocalCommand, "--bootstrap")]
    [InlineData(CommandLineRejection.MistypedLocalCommand, "--recover")]
    [InlineData(CommandLineRejection.MistypedLocalCommand, "/recover-admn")]
    [InlineData(CommandLineRejection.MistypedLocalCommand, "/recover-admin")]
    [InlineData(CommandLineRejection.MistypedLocalCommand, "/bootstrap-admin", "x")]
    [InlineData(CommandLineRejection.MistypedLocalCommand, "--urls", "https://localhost:7155", "--Recover-Admin")]
    [InlineData(CommandLineRejection.SingleDashSwitch, "-recover-admin")]
    [InlineData(CommandLineRejection.SingleDashSwitch, "-recover-admin", "x")]
    [InlineData(CommandLineRejection.SingleDashSwitch, "-recover-admin=x")]
    [InlineData(CommandLineRejection.SingleDashSwitch, "-")]
    [InlineData(CommandLineRejection.SwitchWithoutValue, "--urls")]
    [InlineData(CommandLineRejection.SwitchWithoutValue, "--environment", "--urls", "https://localhost:7155")]
    [InlineData(CommandLineRejection.SwitchWithoutValue, "/urls")]
    [InlineData(CommandLineRejection.SwitchWithoutValue, "--")]
    [InlineData(CommandLineRejection.SwitchWithoutValue, "/")]
    [InlineData(CommandLineRejection.SwitchWithoutValue, "--=x")]
    public void Unknown_mistyped_or_meaningless_switch_is_rejected(
        CommandLineRejection expectedRejection,
        params string[] arguments)
    {
        var result = BootstrapCommandLineParser.ParseDetailed(arguments);

        Assert.Equal(BootstrapCommandLineMode.Invalid, result.Mode);
        Assert.Equal(expectedRejection, result.Rejection);
        Assert.NotNull(result.RejectedArgument);
        Assert.Contains(result.RejectedArgument, arguments);
    }

    [Theory]
    [InlineData("--recover-admin", "--urls")]
    [InlineData("--recover-admin", "--password=x")]
    [InlineData("--recover-admin", "--urls", "https://localhost:7155")]
    [InlineData("--recover-admin", "--ConnectionStrings:DefaultConnection=Data Source=x.db")]
    [InlineData("--bootstrap-admin", "--recover-admin")]
    [InlineData("--recover-admin", "--recover-admin")]
    [InlineData("--urls", "https://localhost:7155", "--recover-admin")]
    public void Local_command_combined_with_any_other_argument_is_rejected(params string[] arguments)
    {
        var result = BootstrapCommandLineParser.ParseDetailed(arguments);

        Assert.Equal(BootstrapCommandLineMode.Invalid, result.Mode);
        Assert.Equal(CommandLineRejection.LocalCommandNotAlone, result.Rejection);
        var message = BootstrapCommandLineParser.DescribeRejection(result);
        Assert.Contains("mora biti jedini argument", message, StringComparison.Ordinal);
        Assert.Contains("ConnectionStrings__DefaultConnection", message, StringComparison.Ordinal);
        // The other arguments may contain a password, so they are never echoed.
        foreach (var other in arguments.Where(argument => argument != result.RejectedArgument))
        {
            Assert.DoesNotContain(other, message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(BootstrapCommandLineMode.None)]
    [InlineData(BootstrapCommandLineMode.Bootstrap, "--bootstrap-admin")]
    [InlineData(BootstrapCommandLineMode.RecoverAdmin, "--recover-admin")]
    [InlineData(BootstrapCommandLineMode.None, "--urls", "https://localhost:7155")]
    [InlineData(BootstrapCommandLineMode.None, "--urls=https://localhost:7155")]
    [InlineData(BootstrapCommandLineMode.None, "--ConnectionStrings:Default=Data Source=x.db")]
    [InlineData(BootstrapCommandLineMode.None, "--ConnectionStrings:DefaultConnection=Data Source=x.db")]
    [InlineData(BootstrapCommandLineMode.None, "--contentRoot", "/var/app")]
    [InlineData(BootstrapCommandLineMode.None, "--environment", "Production", "--urls", "https://localhost:7155")]
    [InlineData(BootstrapCommandLineMode.None, "--SessionLifetime:Offset", "-5")]
    [InlineData(BootstrapCommandLineMode.None, "/urls", "https://localhost:7155")]
    [InlineData(BootstrapCommandLineMode.None, "--applicationName=TransportManager.Api", "--environment=Development")]
    public void Commands_and_legitimate_configuration_overrides_are_accepted(
        BootstrapCommandLineMode expectedMode,
        params string[] arguments)
    {
        var result = BootstrapCommandLineParser.ParseDetailed(arguments);

        Assert.Equal(expectedMode, result.Mode);
        Assert.Equal(CommandLineRejection.None, result.Rejection);
    }

    [Theory]
    [InlineData("--BOOTSTRAP-ADMIN")]
    [InlineData("--Bootstrap-Admin")]
    [InlineData("--RECOVER-ADMIN")]
    [InlineData("--Recover-admin")]
    public void Command_with_different_casing_is_never_a_command_and_never_starts_the_server(string argument)
    {
        // Commands match ordinally; the prefix check is case-insensitive, so a differently
        // cased command is rejected instead of being ignored by configuration.
        Assert.Equal(BootstrapCommandLineMode.Invalid, BootstrapCommandLineParser.Parse([argument]));
    }

    [Fact]
    public void Rejection_message_names_the_argument_and_lists_the_local_commands()
    {
        var message = BootstrapCommandLineParser.DescribeRejection(
            BootstrapCommandLineParser.ParseDetailed(["--recover-admn"]));

        Assert.Contains("--recover-admn", message, StringComparison.Ordinal);
        Assert.Contains("--bootstrap-admin", message, StringComparison.Ordinal);
        Assert.Contains("--recover-admin", message, StringComparison.Ordinal);
        Assert.Contains("Veb server nije pokrenut", message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--recover-admn=Tajna1!x", "--recover-admn=…", "Tajna1!x")]
    [InlineData("-recover-admin=Tajna1!x", "-recover-admin=…", "Tajna1!x")]
    [InlineData("/recover-admn=Tajna1!x", "/recover-admn=…", "Tajna1!x")]
    [InlineData("--bootstrap-admin=Tajna1!x=y", "--bootstrap-admin=…", "Tajna1!x")]
    [InlineData("--=Tajna1!x", "--=…", "Tajna1!x")]
    public void Rejection_message_shows_the_name_up_to_the_equals_sign_and_hides_the_value(
        string argument,
        string expectedShown,
        string hiddenValue)
    {
        var message = BootstrapCommandLineParser.DescribeRejection(
            BootstrapCommandLineParser.ParseDetailed([argument]));

        Assert.Contains($": {expectedShown}.", message, StringComparison.Ordinal);
        Assert.DoesNotContain(hiddenValue, message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--bootstrap-admn")]
    [InlineData("-recover-admin")]
    [InlineData("/recover-admn")]
    [InlineData("--urls")]
    public void Rejection_message_shows_an_argument_without_equals_sign_unchanged(string argument)
    {
        var message = BootstrapCommandLineParser.DescribeRejection(
            BootstrapCommandLineParser.ParseDetailed([argument]));

        Assert.Contains($": {argument}.", message, StringComparison.Ordinal);
        Assert.DoesNotContain("…", message, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_launch_profile_passes_the_argument_check()
    {
        var launchSettingsPath = Path.Combine(
            FindRepositoryRoot(),
            "TransportManager-be", "TransportManager.Api", "Properties", "launchSettings.json");
        using var document = JsonDocument.Parse(File.ReadAllText(launchSettingsPath));
        var profiles = document.RootElement.GetProperty("profiles").EnumerateObject().ToList();
        Assert.NotEmpty(profiles);

        foreach (var profile in profiles)
        {
            var arguments = profile.Value.TryGetProperty("commandLineArgs", out var commandLineArgs)
                ? commandLineArgs.GetString()!.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                : [];

            Assert.NotEqual(
                BootstrapCommandLineMode.Invalid,
                BootstrapCommandLineParser.Parse(arguments));
        }
    }

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "TransportManager.sln")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Repository root not found.");
    }
}
