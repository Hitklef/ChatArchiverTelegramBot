using Microsoft.Extensions.Logging;

namespace ChatArchiverBot.Application.Tests.Fakes;

/// <summary>Keeps what was logged: the level, the name of the event, the text and the named fields.</summary>
internal sealed class RecordingLogger<T> : ILogger<T>
{
    public List<(LogLevel Level, string? Event, string Text, IReadOnlyDictionary<string, object?> Fields)> Records { get; } = [];

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        var fields = (state as IEnumerable<KeyValuePair<string, object?>> ?? []).ToDictionary(pair => pair.Key, pair => pair.Value);
        Records.Add((logLevel, eventId.Name, formatter(state, exception), fields));
    }
}
