using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace TransportManager.Api.Tests.Infrastructure;

internal sealed class ListLoggerProvider : ILoggerProvider
{
    private readonly ConcurrentQueue<LogRecord> records = new();

    /// <summary>The formatted messages, in the order they were logged.</summary>
    public IReadOnlyCollection<string> Entries => records.Select(record => record.Message).ToArray();

    /// <summary>The logged entries with their level, category, and exception.</summary>
    public IReadOnlyCollection<LogRecord> Records => records.ToArray();

    public ILogger CreateLogger(string categoryName) => new ListLogger(categoryName, records);

    public void Dispose()
    {
    }

    internal sealed record LogRecord(
        LogLevel Level,
        string Category,
        string Message,
        Exception? Exception);

    private sealed class ListLogger(string categoryName, ConcurrentQueue<LogRecord> records) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            records.Enqueue(new LogRecord(logLevel, categoryName, formatter(state, exception), exception));
        }
    }
}
