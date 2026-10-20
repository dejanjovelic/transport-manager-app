using TransportManager.Api.LocalCommands.Models;

namespace TransportManager.Api.LocalCommands;

/// <summary>
/// Recognizes the local commands and rejects arguments that would otherwise be ignored by
/// the configuration provider and silently start the web server. Only argument names are
/// checked; a value consumed by the preceding name is never interpreted.
/// </summary>
public static class BootstrapCommandLineParser
{
    public const string BootstrapSwitch = "--bootstrap-admin";
    public const string RecoverSwitch = "--recover-admin";

    private static readonly string[] LocalCommands = [BootstrapSwitch, RecoverSwitch];
    private static readonly string[] LocalCommandPrefixes = ["--bootstrap", "--recover"];

    public static BootstrapCommandLineMode Parse(IReadOnlyList<string> arguments) =>
        ParseDetailed(arguments).Mode;

    public static CommandLineParseResult ParseDetailed(IReadOnlyList<string> arguments)
    {
        // A local command must be the only argument; nothing else, not even an override,
        // may accompany it. Commands match exactly (ordinal).
        var command = arguments.FirstOrDefault(argument =>
            LocalCommands.Contains(argument, StringComparer.Ordinal));
        if (command is not null)
        {
            if (arguments.Count != 1)
            {
                return Invalid(CommandLineRejection.LocalCommandNotAlone, command);
            }

            return new CommandLineParseResult(command == BootstrapSwitch
                ? BootstrapCommandLineMode.Bootstrap
                : BootstrapCommandLineMode.RecoverAdmin);
        }

        // Walks the arguments the way the configuration provider does: "/name" is the same
        // as "--name", and a name without "=" consumes the next argument as its value.
        for (var index = 0; index < arguments.Count; index++)
        {
            var argument = arguments[index];

            if (argument.StartsWith('-') && !argument.StartsWith("--", StringComparison.Ordinal))
            {
                // Without switch mappings, a single-dash name is ignored or makes startup fail.
                return Invalid(CommandLineRejection.SingleDashSwitch, argument);
            }

            if (!argument.StartsWith("--", StringComparison.Ordinal) && !argument.StartsWith('/'))
            {
                // A positional value that no name consumed; the provider ignores it.
                continue;
            }

            var normalized = argument.StartsWith('/') ? $"--{argument[1..]}" : argument;
            var separator = normalized.IndexOf('=');
            var name = separator < 0 ? normalized : normalized[..separator];

            if (LocalCommandPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            {
                return Invalid(CommandLineRejection.MistypedLocalCommand, argument);
            }

            if (name.Length <= 2)
            {
                return Invalid(CommandLineRejection.SwitchWithoutValue, argument);
            }

            if (separator >= 0)
            {
                continue;
            }

            var hasValue = index + 1 < arguments.Count
                && !arguments[index + 1].StartsWith("--", StringComparison.Ordinal);
            if (!hasValue)
            {
                return Invalid(CommandLineRejection.SwitchWithoutValue, argument);
            }

            index++;
        }

        return new CommandLineParseResult(BootstrapCommandLineMode.None);
    }

    public static string DescribeRejection(CommandLineParseResult result) => result.Rejection switch
    {
        CommandLineRejection.LocalCommandNotAlone =>
            $"Lokalna komanda {result.RejectedArgument} mora biti jedini argument komandne linije. "
            + "Bazu podataka možete izabrati promenljivom okruženja ConnectionStrings__DefaultConnection. "
            + "Ništa nije pokrenuto.",
        _ =>
            $"Nepoznat ili neispravan argument komandne linije: {DisplayName(result.RejectedArgument)}. "
            + $"Dostupne lokalne komande su {BootstrapSwitch} i {RecoverSwitch}, svaka kao jedini argument. "
            + "Veb server nije pokrenut."
    };

    // A value typed after "=" may be a password, so only the name is shown.
    private static string? DisplayName(string? argument)
    {
        var separator = argument?.IndexOf('=') ?? -1;
        return separator < 0 ? argument : $"{argument![..(separator + 1)]}…";
    }

    private static CommandLineParseResult Invalid(CommandLineRejection rejection, string argument) =>
        new(BootstrapCommandLineMode.Invalid, rejection, argument);
}
