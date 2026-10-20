using TransportManager.Api.LocalCommands;

namespace TransportManager.Api.Infrastructure;

/// <summary>
/// An elevated administrator token on Windows, root on Unix. There is intentionally no
/// configuration, environment, or development switch that bypasses this check.
/// </summary>
public sealed class ProcessElevation : IProcessElevation
{
    public bool IsElevated() => Environment.IsPrivilegedProcess;
}
