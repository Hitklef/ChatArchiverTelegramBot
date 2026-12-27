using System.Globalization;
using ChatArchiverBot.Application.Events;
using ChatArchiverBot.Domain.Monitoring;

namespace ChatArchiverBot.Application.Monitoring;

/// <summary>Once a minute: finds readers that stay behind and sends what has become due on the board.</summary>
public sealed class Watchdog
{
    private readonly IncidentDesk _incidents;
    private readonly ReaderSignals _signals;
    private readonly TimeProvider _clock;
    private readonly TimeSpan _lagTolerance;

    public Watchdog(IncidentDesk incidents, ReaderSignals signals, TimeProvider clock, TimeSpan lagTolerance)
    {
        _incidents = incidents;
        _signals = signals;
        _clock = clock;
        _lagTolerance = lagTolerance;
    }

    /// <summary>
    /// All readers are judged in one change of the board: announcing in between would tell people
    /// about a reader that the very next check finds healthy.
    /// </summary>
    public Task RunOnceAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = _clock.GetUtcNow();
        ReaderHealth[] observed = [.. _signals.All.Select(signal => Observe(signal, now))];
        return _incidents.ObserveAsync(observed, cancellationToken);
    }

    private ReaderHealth Observe(ReaderSignal signal, DateTimeOffset now)
    {
        var key = new IncidentKey(signal.LagKind);
        if (signal.PendingSince is { } since && now - since > _lagTolerance)
        {
            string behind = ((int)(now - since).TotalSeconds).ToString(CultureInfo.InvariantCulture);
            return new ReaderHealth(key, $"{signal.ReaderName}: {behind} s");
        }

        return new ReaderHealth(key, null);
    }
}
