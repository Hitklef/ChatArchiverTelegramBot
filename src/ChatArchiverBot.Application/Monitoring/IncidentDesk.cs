using ChatArchiverBot.Application.Events;
using ChatArchiverBot.Domain;
using ChatArchiverBot.Domain.Monitoring;
using Microsoft.Extensions.Logging;

namespace ChatArchiverBot.Application.Monitoring;

/// <summary>
/// The only way to the incident board. The board is the one mutable state shared by the update
/// path, the readers and the watchdog, so every access goes through one lock here.
/// </summary>
public sealed partial class IncidentDesk : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly SemaphoreSlim _announcing = new(1, 1);
    private readonly IIncidentBoardStore _store;
    private readonly IAdminNotifier _notifier;
    private readonly DomainEventDispatcher _dispatcher;
    private readonly TimeZoneInfo _zone;
    private readonly TimeProvider _clock;
    private readonly ILogger<IncidentDesk> _logger;
    private IncidentBoard? _board;

    public IncidentDesk(
        IIncidentBoardStore store,
        IAdminNotifier notifier,
        DomainEventDispatcher dispatcher,
        TimeZoneInfo zone,
        TimeProvider clock,
        ILogger<IncidentDesk> logger)
    {
        _store = store;
        _notifier = notifier;
        _dispatcher = dispatcher;
        _zone = zone;
        _clock = clock;
        _logger = logger;
    }

    public Task ReportAsync(IncidentKey key, string reason, CancellationToken cancellationToken)
    {
        LogIncidentReported(key.ToString(), reason);
        return ChangeAsync((board, now) => board.Report(key, reason, now), cancellationToken);
    }

    public Task ClearAsync(IncidentKey key, CancellationToken cancellationToken) =>
        ChangeAsync((board, now) => board.Clear(key, now), cancellationToken);

    /// <summary>Sends whatever has become due: an incident that outlasted its threshold, a reminder, an ending.</summary>
    public Task AnnounceDueAsync(CancellationToken cancellationToken) =>
        ChangeAsync((_, _) => { }, cancellationToken);

    /// <summary>Applies several observations as one change and then sends what is due.</summary>
    public Task ObserveAsync(IReadOnlyList<ReaderHealth> observed, CancellationToken cancellationToken) =>
        ChangeAsync((board, now) => Apply(board, observed, now), cancellationToken);

    public void Dispose()
    {
        _gate.Dispose();
        _announcing.Dispose();
    }

    private static void Apply(IncidentBoard board, IReadOnlyList<ReaderHealth> observed, DateTimeOffset now)
    {
        foreach (ReaderHealth health in observed)
        {
            if (health.FailureReason is { } reason)
            {
                board.Report(health.Key, reason, now);
            }
            else
            {
                board.Clear(health.Key, now);
            }
        }
    }

    private async Task ChangeAsync(Action<IncidentBoard, DateTimeOffset> change, CancellationToken cancellationToken)
    {
        await UnderGateAsync(change, cancellationToken);
        await AnnounceAsync(cancellationToken);
    }

    /// <summary>One change of the board: nothing here waits for anything but the local disk.</summary>
    private async Task UnderGateAsync(Action<IncidentBoard, DateTimeOffset> change, CancellationToken cancellationToken)
    {
        IReadOnlyList<IDomainEvent> events;
        await _gate.WaitAsync(cancellationToken);
        try
        {
            _board ??= await _store.LoadAsync(cancellationToken);
            IncidentState[] before = Snapshot(_board);
            change(_board, _clock.GetUtcNow());
            if (!before.SequenceEqual(Snapshot(_board)))
            {
                await TrySaveAsync(_board, cancellationToken);
            }

            events = _board.DequeueEvents();
        }
        finally
        {
            _gate.Release();
        }

        // A failing handler of an incident event is only logged: reporting it here would loop.
        await _dispatcher.DispatchAsync(events, cancellationToken);
    }

    /// <summary>
    /// Sends what is due. The board is not held while Telegram is waited for: a slow or silent
    /// Telegram must not hold up the archive, which touches the board with every batch. One caller
    /// sends at a time; the others leave it to that one, so nothing is sent twice.
    /// </summary>
    private async Task AnnounceAsync(CancellationToken cancellationToken)
    {
        if (!await _announcing.WaitAsync(TimeSpan.Zero, cancellationToken))
        {
            return;
        }

        try
        {
            IReadOnlyList<DueNotice> due = [];
            await UnderGateAsync((board, now) => due = board.CollectDue(now), cancellationToken);
            foreach (DueNotice notice in due)
            {
                await SendAsync(notice, cancellationToken);
            }
        }
        finally
        {
            _announcing.Release();
        }
    }

    private async Task SendAsync(DueNotice notice, CancellationToken cancellationToken)
    {
        if (await _notifier.SendAsync(AlertText.For(notice, _zone), cancellationToken))
        {
            await UnderGateAsync((board, now) => board.MarkAnnounced(notice, now), cancellationToken);
        }
    }

    /// <summary>The alert has already gone out; a board that cannot be saved (a full disk) stays in memory.</summary>
    private async Task TrySaveAsync(IncidentBoard board, CancellationToken cancellationToken)
    {
        try
        {
            await _store.SaveAsync(board, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogBoardNotSaved(exception);
        }
    }

    /// <summary>
    /// What is worth a write to disk: which incidents exist and what was announced. The counter of
    /// repeats is left out, or a hundred identical errors would mean a hundred writes; it is saved
    /// with the next change that matters.
    /// </summary>
    private static IncidentState[] Snapshot(IncidentBoard board) =>
        [.. board.Incidents.Select(incident => incident.ToState() with { Occurrences = 0, LastReason = string.Empty })];

    [LoggerMessage(EventId = 1300, EventName = "IncidentReported", Level = LogLevel.Warning,
        Message = "Incident {IncidentKey} reported: {Reason}")]
    private partial void LogIncidentReported(string incidentKey, string reason);

    [LoggerMessage(EventId = 1301, EventName = "IncidentBoardNotSaved", Level = LogLevel.Error,
        Message = "Incident board could not be saved; it is kept in memory")]
    private partial void LogBoardNotSaved(Exception exception);
}
