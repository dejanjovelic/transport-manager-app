namespace TransportManager.Api.LocalCommands;

public enum BootstrapCommandLineMode
{
    None,
    Bootstrap,
    Invalid
}

public static class BootstrapCommandLineParser
{
    private const string BootstrapSwitch = "--bootstrap-admin";

    public static BootstrapCommandLineMode Parse(IReadOnlyList<string> arguments)
    {
        var containsBootstrapSwitch = arguments.Any(argument =>
            string.Equals(argument, BootstrapSwitch, StringComparison.Ordinal)
            || argument.StartsWith($"{BootstrapSwitch}=", StringComparison.Ordinal));

        if (!containsBootstrapSwitch)
        {
            return BootstrapCommandLineMode.None;
        }

        return arguments.Count == 1
               && string.Equals(arguments[0], BootstrapSwitch, StringComparison.Ordinal)
            ? BootstrapCommandLineMode.Bootstrap
            : BootstrapCommandLineMode.Invalid;
    }
}
