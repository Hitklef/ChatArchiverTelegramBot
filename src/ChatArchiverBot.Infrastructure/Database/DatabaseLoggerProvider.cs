using Microsoft.Extensions.Logging;

namespace ChatArchiverBot.Infrastructure.Database;

/// <summary>Sends the technical log to the database through a queue, next to the console.</summary>
[ProviderAlias("Database")]
public sealed class DatabaseLoggerProvider : ILoggerProvider
{
    private readonly LogBacklog _queue;
    private readonly TimeProvider _clock;

    public DatabaseLoggerProvider(LogBacklog queue, TimeProvider clock)
    {
        _queue = queue;
        _clock = clock;
    }

    public ILogger CreateLogger(string categoryName) => new DatabaseLogger(categoryName, _queue, _clock);

    public void Dispose()
    {
        // The queue belongs to the container; nothing here to release.
    }
}
