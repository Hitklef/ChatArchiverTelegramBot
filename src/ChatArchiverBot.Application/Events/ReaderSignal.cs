using ChatArchiverBot.Domain.Monitoring;

namespace ChatArchiverBot.Application.Events;

/// <summary>
/// Tells one reader of the archive files that there is something new and remembers since when it
/// has unprocessed data. Each reader has its own signal, so a fast reader cannot hide a slow one.
/// </summary>
public sealed class ReaderSignal : IDisposable
{
    private readonly Lock _gate = new();
    private readonly SemaphoreSlim _wake = new(0, 1);
    private long _version;
    private DateTimeOffset? _pendingSince;

    public ReaderSignal(string readerName, IncidentKind lagKind)
    {
        ReaderName = readerName;
        LagKind = lagKind;
    }

    public string ReaderName { get; }

    /// <summary>The incident reported when this reader stays behind.</summary>
    public IncidentKind LagKind { get; }

    public long Version
    {
        get
        {
            lock (_gate)
            {
                return _version;
            }
        }
    }

    public DateTimeOffset? PendingSince
    {
        get
        {
            lock (_gate)
            {
                return _pendingSince;
            }
        }
    }

    public void Notify(DateTimeOffset now)
    {
        lock (_gate)
        {
            _version++;
            _pendingSince ??= now;
            if (_wake.CurrentCount == 0)
            {
                _wake.Release();
            }
        }
    }

    /// <summary>The reader has work it could not finish. Unlike <see cref="Notify"/> this does not wake it: it retries at its own pace.</summary>
    public void MarkPending(DateTimeOffset now)
    {
        lock (_gate)
        {
            _version++;
            _pendingSince ??= now;
        }
    }

    /// <summary>The reader processed everything that existed when it read <paramref name="seenVersion"/>.</summary>
    public void MarkCaughtUp(long seenVersion)
    {
        lock (_gate)
        {
            if (_version == seenVersion)
            {
                _pendingSince = null;
            }
        }
    }

    /// <summary>Waits for a notification, but not longer than <paramref name="timeout"/>.</summary>
    public Task WaitAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        _wake.WaitAsync(timeout, cancellationToken);

    public void Dispose() => _wake.Dispose();
}
