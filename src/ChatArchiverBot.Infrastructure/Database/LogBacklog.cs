using System.Threading.Channels;

namespace ChatArchiverBot.Infrastructure.Database;

/// <summary>
/// The log records waiting for the database. The queue is bounded and never makes the writer of
/// a log line wait: when it is full the line is dropped and counted.
/// </summary>
public sealed class LogBacklog
{
    private readonly Channel<LogRecord> _records;
    private long _dropped;

    public LogBacklog(int capacity)
    {
        var options = new BoundedChannelOptions(capacity) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true };
        _records = Channel.CreateBounded<LogRecord>(options, _ => Interlocked.Increment(ref _dropped));
    }

    public void Add(LogRecord record) => _records.Writer.TryWrite(record);

    /// <summary>How many records were dropped since the last call.</summary>
    public long TakeDropped() => Interlocked.Exchange(ref _dropped, 0);

    /// <summary>Waits for the first record and returns it with whatever else is already waiting.</summary>
    public async Task<IReadOnlyList<LogRecord>> ReadBatchAsync(int limit, CancellationToken cancellationToken)
    {
        var batch = new List<LogRecord> { await _records.Reader.ReadAsync(cancellationToken) };
        while (batch.Count < limit && _records.Reader.TryRead(out LogRecord? next))
        {
            batch.Add(next);
        }

        return batch;
    }
}
