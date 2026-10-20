namespace TransportManager.Api.LocalCommands.Models;

public enum CommandLineRejection
{
    None,
    LocalCommandNotAlone,
    MistypedLocalCommand,
    SingleDashSwitch,
    SwitchWithoutValue
}
