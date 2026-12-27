using ChatArchiverBot.Application.Events;
using Microsoft.Extensions.Logging;

namespace ChatArchiverBot.Application.Archiving;

/// <summary>
/// Runs one reader: after a signal, and once a minute without one. A failed pass leaves the
/// signal pending, so the watchdog sees the reader fall behind.
/// </summary>
public sealed partial class ReaderLoop
{
    private readonly IArchiveReader _reader;
    private readonly ReaderSignal _signal;
    private readonly TimeSpan _idlePeriod;
    private readonly TimeProvider _clock;
    private readonly ILogger<ReaderLoop> _logger;

    public ReaderLoop(IArchiveReader reader, ReaderSignal signal, TimeSpan idlePeriod, TimeProvider clock, ILogger<ReaderLoop> logger)
    {
        _reader = reader;
        _signal = signal;
        _idlePeriod = idlePeriod;
        _clock = clock;
        _logger = logger;
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            await RunOnceAsync(cancellationToken);
            await _signal.WaitAsync(_idlePeriod, cancellationToken);
        }
    }

    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        long seen = _signal.Version;
        try
        {
            await _reader.RunOnceAsync(cancellationToken);
            _signal.MarkCaughtUp(seen);
        }
#pragma warning disable CA1031 // A reader must survive any failure of its copy: the next pass retries from its own position.
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            // Unfinished work is pending work, also when no new line woke the reader: the watchdog must see it.
            _signal.MarkPending(_clock.GetUtcNow());
            LogReaderFailed(exception, _signal.ReaderName);
        }
    }

    [LoggerMessage(EventId = 1200, EventName = "ReaderFailed", Level = LogLevel.Error, Message = "Reader {Reader} failed")]
    private partial void LogReaderFailed(Exception exception, string reader);
}
