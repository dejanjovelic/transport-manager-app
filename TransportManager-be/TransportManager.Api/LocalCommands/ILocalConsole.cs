namespace TransportManager.Api.LocalCommands;

public interface ILocalConsole
{
    void Write(string value);

    void WriteLine(string value);

    /// <summary>Writes a refusal or failure message to the error stream.</summary>
    void WriteErrorLine(string value) => WriteLine(value);

    string? ReadLine();

    string ReadSecret();
}
