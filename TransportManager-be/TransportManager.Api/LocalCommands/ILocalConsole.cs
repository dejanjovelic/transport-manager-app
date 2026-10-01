namespace TransportManager.Api.LocalCommands;

public interface ILocalConsole
{
    void Write(string value);

    void WriteLine(string value);

    string? ReadLine();

    string ReadSecret();
}
