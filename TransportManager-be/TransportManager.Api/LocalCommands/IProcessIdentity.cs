namespace TransportManager.Api.LocalCommands;

public interface IProcessIdentity
{
    /// <summary>The operating-system account running the process, as DOMAIN\user.</summary>
    string GetAccountName();
}
