using System.Globalization;
using Microsoft.Extensions.Logging;

namespace ChatArchiverBot.Infrastructure.Database;

/// <summary>
/// Moves the log from the queue to the database in batches. A database that is down costs log
/// lines, never the work of the bot; when it is back, one marker line says how many were lost.
/// </summary>
public sealed class OpsLogPump
{
    public const int GapEventId = 3000;
    private const int BatchSize = 200;

    private readonly LogBacklog _queue;
    private readonly IOpsLogStore _store;
    private readonly TimeProvider _clock;
    private readonly TimeSpan _retryDelay;
    private long _lost;

    public OpsLogPump(LogBacklog queue, IOpsLogStore store, TimeProvider clock, TimeSpan retryDelay)
    {
        _queue = queue;
        _store = store;
        _clock = clock;
        _retryDelay = retryDelay;
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            await PumpOnceAsync(cancellationToken);
        }
    }

    public async Task PumpOnceAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<LogRecord> batch = await _queue.ReadBatchAsync(BatchSize, cancellationToken);
        _lost += _queue.TakeDropped();
        try
        {
            await _store.WriteAsync(WithGapMarker(batch), cancellationToken);
            _lost = 0;
        }
#pragma warning disable CA1031 // Whatever the database fails with, the log is the thing to lose, not the bot.
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            _lost += batch.Count;
            await Task.Delay(_retryDelay, _clock, cancellationToken);
        }
    }

    private IReadOnlyList<LogRecord> WithGapMarker(IReadOnlyList<LogRecord> batch)
    {
        if (_lost == 0)
        {
            return batch;
        }

        string lost = _lost.ToString(CultureInfo.InvariantCulture);
        var marker = new LogRecord(
            _clock.GetUtcNow(),
            LogLevel.Warning,
            typeof(OpsLogPump).FullName!, // A named type always has a full name.
            GapEventId,
            "LogGap",
            $"{lost} log records were not written to the database",
            $$"""{"Lost":"{{lost}}"}""",
            null);
        return [marker, .. batch];
    }
}
