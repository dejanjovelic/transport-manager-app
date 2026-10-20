using TransportManager.Api.LocalCommands;

namespace TransportManager.Api.Infrastructure;

public sealed class ProcessIdentity : IProcessIdentity
{
    public string GetAccountName() => $@"{Environment.UserDomainName}\{Environment.UserName}";
}
