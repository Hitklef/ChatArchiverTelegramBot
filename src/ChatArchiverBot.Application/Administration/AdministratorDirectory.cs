using ChatArchiverBot.Domain.Chats;
using Microsoft.Extensions.Logging;

namespace ChatArchiverBot.Application.Administration;

/// <summary>
/// The list of administrators the bot works with right now. Rights and alerts read it from memory
/// and never wait for the store. A change goes to the store first and takes effect at once;
/// changes and refreshes run one at a time, so an older reading never replaces a newer change.
/// The copy on disk is never allowed to hold a right the store has taken away.
/// </summary>
public sealed partial class AdministratorDirectory : IDisposable
{
    private readonly IAdministratorStore _store;
    private readonly IAdministratorCopy _copy;
    private readonly ILogger<AdministratorDirectory> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile Administrators _current;
    private bool _isLoaded;

    /// <summary>What the copy holds, when that is known: an unchanged list is not written again every minute.</summary>
    private IReadOnlyList<Administrator>? _copied;

    public AdministratorDirectory(
        Administrators superAdministrators, IAdministratorStore store, IAdministratorCopy copy, ILogger<AdministratorDirectory> logger)
    {
        _current = superAdministrators;
        _store = store;
        _copy = copy;
        _logger = logger;
    }

    public Administrators Current => _current;

    /// <summary>
    /// Reads the list from the store and renews the copy. While the store does not answer the list
    /// stays as it is; before the first reading it is taken from the copy, and without a copy only
    /// the super administrators are known. Never throws for a failure of the store or of the copy.
    /// </summary>
    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await ReadStoredAsync(mayStartFromCopy: !_isLoaded, cancellationToken);
            _isLoaded = true;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<AdditionOutcome> AddAsync(UserId actor, Administrator candidate, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            // Asked again here: the actor may have lost the rights while waiting for the turn.
            AdditionOutcome outcome = _current.Contains(actor) ? _current.CheckAddition(actor, candidate.Id) : AdditionOutcome.NotAllowed;
            return outcome == AdditionOutcome.Added ? await StoreAdditionAsync(candidate, cancellationToken) : outcome;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<Removal> RemoveAsync(UserId actor, UserId target, DateTimeOffset at, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            RemovalOutcome outcome = _current.Contains(actor) ? _current.CheckRemoval(actor, target) : RemovalOutcome.NotFound;
            return outcome == RemovalOutcome.Removed && _current.Find(target) is { } found
                ? await StoreRemovalAsync(found, actor, at, cancellationToken)
                : new Removal(outcome, null);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    private async Task ReadStoredAsync(bool mayStartFromCopy, CancellationToken cancellationToken)
    {
        try
        {
            IReadOnlyList<Administrator> stored = await _store.ReadAsync(cancellationToken);
            await PublishAsync(_current.WithStored(stored), cancellationToken);
        }
        catch (AdministratorsUnavailableException exception)
        {
            LogStoreNotRead(exception.InnerException?.GetType().Name ?? nameof(AdministratorsUnavailableException));
            await StartFromCopyAsync(mayStartFromCopy, cancellationToken);
        }
    }

    /// <summary>Only at the first reading: later, and after any change, the list in memory is at least as new as the copy.</summary>
    private async Task StartFromCopyAsync(bool mayStartFromCopy, CancellationToken cancellationToken)
    {
        if (!mayStartFromCopy)
        {
            return;
        }

        IReadOnlyList<Administrator>? copied = await _copy.ReadAsync(cancellationToken);
        _current = _current.WithStored(copied ?? []);
        LogStartedFromCopy(_current.Visible.Count, copied is not null);
    }

    private async Task<AdditionOutcome> StoreAdditionAsync(Administrator candidate, CancellationToken cancellationToken)
    {
        try
        {
            if (await _store.AddAsync(candidate, cancellationToken))
            {
                await PublishAsync(_current.With(candidate), cancellationToken);
                return AdditionOutcome.Added;
            }
        }
        catch (AdministratorsUnavailableException)
        {
            // The answer may have been lost after the change was stored: what the store holds now decides.
            await ReadStoredAsync(mayStartFromCopy: false, cancellationToken);
            return _current.Find(candidate.Id) is null ? AdditionOutcome.Unavailable : AdditionOutcome.Added;
        }

        // Somebody stored this person past the bot; the list in memory was behind.
        await ReadStoredAsync(mayStartFromCopy: false, cancellationToken);
        return AdditionOutcome.AlreadyThere;
    }

    /// <summary>
    /// The copy goes first: were the process to die between the store and the copy, an old copy
    /// would give the right back at a start without the store. No copy at all gives nobody anything.
    /// </summary>
    private async Task<Removal> StoreRemovalAsync(Administrator found, UserId actor, DateTimeOffset at, CancellationToken cancellationToken)
    {
        _copied = null;
        if (!_copy.Discard())
        {
            LogCopyNotDiscarded();
            return new Removal(RemovalOutcome.Unavailable, null);
        }

        try
        {
            if (await _store.RemoveAsync(found, actor, at, cancellationToken))
            {
                await PublishAsync(_current.Without(found.Id), cancellationToken);
                return new Removal(RemovalOutcome.Removed, found);
            }
        }
        catch (AdministratorsUnavailableException)
        {
            return await ReconcileRemovalAsync(found, cancellationToken);
        }

        // Somebody removed this person past the bot; the list in memory was behind.
        await ReadStoredAsync(mayStartFromCopy: false, cancellationToken);
        return new Removal(RemovalOutcome.NotFound, null);
    }

    /// <summary>
    /// The store did not answer, and the removal may or may not be in it. What it holds now decides;
    /// while it stays silent the others get their copy back, without the one whose right is in doubt.
    /// </summary>
    private async Task<Removal> ReconcileRemovalAsync(Administrator found, CancellationToken cancellationToken)
    {
        await ReadStoredAsync(mayStartFromCopy: false, cancellationToken);
        if (_current.Find(found.Id) is null)
        {
            return new Removal(RemovalOutcome.Removed, found);
        }

        if (_copied is null)
        {
            await WriteCopyAsync(_current.Without(found.Id).Stored, cancellationToken);
            _copied = null;
        }

        return new Removal(RemovalOutcome.Unavailable, null);
    }

    /// <summary>The store already holds the change, so it is in force whatever happens to the copy.</summary>
    private async Task PublishAsync(Administrators administrators, CancellationToken cancellationToken)
    {
        _current = administrators;
        if (_copied is not null && _copied.SequenceEqual(administrators.Stored))
        {
            return;
        }

        await WriteCopyAsync(administrators.Stored, cancellationToken);
    }

    /// <summary>A copy that cannot be written is removed: an old one could give back a right that was taken.</summary>
    private async Task WriteCopyAsync(IReadOnlyList<Administrator> stored, CancellationToken cancellationToken)
    {
        try
        {
            await _copy.WriteAsync(stored, cancellationToken);
            _copied = stored;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _copied = null;
            LogCopyNotWritten(exception.GetType().Name, _copy.Discard());
        }
    }

    [LoggerMessage(EventId = 1500, EventName = "AdministratorsNotRead", Level = LogLevel.Warning,
        Message = "The list of administrators cannot be read from the database, the list in memory stays: {Failure}")]
    private partial void LogStoreNotRead(string failure);

    [LoggerMessage(EventId = 1501, EventName = "AdministratorsFromCopy", Level = LogLevel.Warning,
        Message = "The bot starts with {Count} administrators besides the super administrators; a copy on disk was found: {HasCopy}")]
    private partial void LogStartedFromCopy(int count, bool hasCopy);

    [LoggerMessage(EventId = 1502, EventName = "AdministratorsCopyNotWritten", Level = LogLevel.Error,
        Message = "The copy of the list of administrators was not written: {Failure}. The old copy was removed: {Removed}; if it was not, it may be out of date until the next refresh")]
    private partial void LogCopyNotWritten(string failure, bool removed);

    [LoggerMessage(EventId = 1503, EventName = "AdministratorsCopyNotDiscarded", Level = LogLevel.Error,
        Message = "The copy of the list of administrators could not be removed, so no administrator is removed now")]
    private partial void LogCopyNotDiscarded();
}
