namespace TransportManager.Api.LocalCommands.Models;

public sealed record CommandLineParseResult(
    BootstrapCommandLineMode Mode,
    CommandLineRejection Rejection = CommandLineRejection.None,
    string? RejectedArgument = null);
