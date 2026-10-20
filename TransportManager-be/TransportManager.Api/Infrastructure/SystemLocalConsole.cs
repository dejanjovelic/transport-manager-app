using System.Text;
using TransportManager.Api.LocalCommands;

namespace TransportManager.Api.Infrastructure;

public sealed class SystemLocalConsole : ILocalConsole
{
    private bool outputEncodingSet;

    public void Write(string value)
    {
        EnsureUtf8Output();
        Console.Write(value);
    }

    public void WriteLine(string value)
    {
        EnsureUtf8Output();
        Console.WriteLine(value);
    }

    public void WriteErrorLine(string value)
    {
        EnsureUtf8Output();
        Console.Error.WriteLine(value);
    }

    // Serbian messages need UTF-8; the default console code page (e.g. 437) replaces
    // š, đ, č and ć. Set on first output, so only a running local command changes it.
    private void EnsureUtf8Output()
    {
        if (outputEncodingSet)
        {
            return;
        }

        outputEncodingSet = true;
        try
        {
            Console.OutputEncoding = Encoding.UTF8;
        }
        catch (IOException)
        {
            // Without a console the encoding cannot be changed; the messages are still written.
        }
    }

    public string? ReadLine() => Console.ReadLine();

    public string ReadSecret()
    {
        var value = new StringBuilder();

        while (true)
        {
            var key = Console.ReadKey(intercept: true);

            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                return value.ToString();
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                if (value.Length > 0)
                {
                    value.Length--;
                }

                continue;
            }

            if (!char.IsControl(key.KeyChar))
            {
                value.Append(key.KeyChar);
            }
        }
    }
}
