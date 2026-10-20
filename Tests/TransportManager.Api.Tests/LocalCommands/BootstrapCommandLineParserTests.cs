using TransportManager.Api.LocalCommands;
using TransportManager.Api.LocalCommands.Models;

namespace TransportManager.Api.Tests.LocalCommands;

public sealed class BootstrapCommandLineParserTests
{
    [Fact]
    public void Exact_bootstrap_switch_selects_bootstrap_mode()
    {
        Assert.Equal(
            BootstrapCommandLineMode.Bootstrap,
            BootstrapCommandLineParser.Parse(["--bootstrap-admin"]));
    }

    [Theory]
    [InlineData("--bootstrap-admin", "Privremena1!")]
    [InlineData("--bootstrap-admin", "--password=Privremena1!")]
    [InlineData("--username=administrator", "--bootstrap-admin")]
    [InlineData("--bootstrap-admin=Privremena1!")]
    public void Additional_bootstrap_arguments_are_rejected(params string[] arguments)
    {
        Assert.Equal(
            BootstrapCommandLineMode.Invalid,
            BootstrapCommandLineParser.Parse(arguments));
    }

    [Fact]
    public void Unrelated_host_arguments_do_not_select_bootstrap_mode()
    {
        Assert.Equal(
            BootstrapCommandLineMode.None,
            BootstrapCommandLineParser.Parse(["--urls", "http://localhost:5000"]));
    }
}
