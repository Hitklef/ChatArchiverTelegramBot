using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace ChatArchiverBot.Host.Tests;

/// <summary>Keeps everything the service logs, at every level, with fields and exceptions.</summary>
internal sealed class LogCollector : ILoggerProvider
{
    public ConcurrentQueue<string> Lines { get; } = new();

    public ILogger CreateLogger(string categoryName) => new Collector(Lines);

    public void Dispose()
    {
        // Nothing to release.
    }

    private sealed class Collector : ILogger
    {
        private readonly ConcurrentQueue<string> _lines;

        public Collector(ConcurrentQueue<string> lines)
        {
            _lines = lines;
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            string fields = state is IEnumerable<KeyValuePair<string, object?>> pairs ? string.Join(';', pairs.Select(pair => $"{pair.Key}={pair.Value}")) : string.Empty;
            _lines.Enqueue($"{logLevel} {eventId.Name}: {formatter(state, exception)} | {fields} | {exception}");
        }
    }
}
