using ChatArchiverBot.Application.Administration;
using ChatArchiverBot.Application.Chats;
using ChatArchiverBot.Application.Events;
using ChatArchiverBot.Application.Monitoring;
using ChatArchiverBot.Domain;
using ChatArchiverBot.Domain.Archive;
using ChatArchiverBot.Domain.Chats;
using ChatArchiverBot.Domain.Monitoring;
using Microsoft.Extensions.Logging;

namespace ChatArchiverBot.Application.Archiving;

/// <summary>
/// Writes one batch of updates into the queue of each chat. Safe to run again with the same batch: nothing is
/// lost, and what was already queued is queued once more and dropped by key where the archive is read.
/// </summary>
public sealed partial class RecordUpdates
{
    private static readonly IncidentKey HandlerFailing = new(IncidentKind.EventHandlerFailing);
    private readonly ChatDirectory _directory;
    private readonly IOutbox _outbox;
    private readonly DomainEventDispatcher _dispatcher;
    private readonly IncidentDesk _incidents;
    private readonly ArchivingRules _rules;
    private readonly AdministratorDirectory _administrators;
    private readonly TimeProvider _clock;
    private readonly ReaderSignals _signals;
    private readonly ILogger<RecordUpdates> _logger;
    private int _appended;

    public RecordUpdates(
        ChatDirectory directory,
        IOutbox outbox,
        DomainEventDispatcher dispatcher,
        IncidentDesk incidents,
        ArchivingRules rules,
        AdministratorDirectory administrators,
        ReaderSignals signals,
        TimeProvider clock,
        ILogger<RecordUpdates> logger)
    {
        _directory = directory;
        _outbox = outbox;
        _dispatcher = dispatcher;
        _incidents = incidents;
        _rules = rules;
        _administrators = administrators;
        _signals = signals;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>Returns after the lines are safely in the queue and the events are dispatched; only then may the batch be confirmed.</summary>
    public async Task ExecuteAsync(IReadOnlyList<IncomingUpdate> updates, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(updates);
        var events = new List<IDomainEvent>();
        try
        {
            await _directory.RefreshAsync(cancellationToken);
            foreach (IncomingUpdate update in updates)
            {
                await RecordAsync(update, events, cancellationToken);
            }

            _outbox.Flush();
            WakeDelivery();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The batch is not confirmed and arrives again. What it already queued stays queued: a repeat, not a loss.
            _outbox.Discard();
            _directory.Distrust();
            throw;
        }

        await DispatchAsync(events, cancellationToken);
    }

    private Task RecordAsync(IncomingUpdate update, List<IDomainEvent> events, CancellationToken cancellationToken) =>
        update switch
        {
            GroupEntry group => RecordEntryAsync(group, events, cancellationToken),
            BotMembershipChange change => RecordMembershipAsync(change, events, cancellationToken),
            ChatLost lost => RecordLossAsync(lost, events, cancellationToken),
            _ => Task.CompletedTask,
        };

    private async Task RecordEntryAsync(GroupEntry group, List<IDomainEvent> events, CancellationToken cancellationToken)
    {
        ChatRegistry registry = _directory.Registry;
        ArchiveEntry entry = group.Entry;
        if (ApplyChatChange(registry, entry))
        {
            await _directory.SaveAsync(cancellationToken);
            events.AddRange(registry.DequeueEvents());
        }

        ArchivedChat? chat = registry.Find(entry.ChatId);
        if (chat is null)
        {
            await _incidents.ReportAsync(Unregistered(entry.ChatId), $"«{group.ChatTitle}» ({entry.ChatId})", cancellationToken);
            return;
        }

        if (!chat.IsActive)
        {
            LogInactiveChatSkipped(chat.Folder.Value, entry.ChatId.Value);
            return;
        }

        Append(chat.Folder, Placed(entry, chat));
    }

    /// <summary>The entry with the place its file will have in the archive: said now, while the file itself follows later.</summary>
    private ArchiveEntry Placed(ArchiveEntry entry, ArchivedChat chat)
    {
        ArchiveMonth month = ArchiveMonth.Of(entry.OccurredAt, _rules.Zone);
        return AttachmentPath.For(entry, month, chat.NumberingOf(entry.ChatId), _rules.Zone) is { } path ? entry.StoredAt(path) : entry;
    }

    private static bool ApplyChatChange(ChatRegistry registry, ArchiveEntry entry) =>
        entry.Service switch
        {
            { Kind: ServiceKind.NewTitle, Title: { } title } => registry.Rename(entry.ChatId, title),
            { Kind: ServiceKind.Migrated, OldChatId: { } oldChat, NewChatId: { } newChat } => registry.Migrate(oldChat, newChat),
            _ => false,
        };

    private async Task RecordMembershipAsync(
        BotMembershipChange change, List<IDomainEvent> events, CancellationToken cancellationToken)
    {
        await _incidents.ClearAsync(Unregistered(change.ChatId), cancellationToken);
        if (change.IsMember == change.WasMember)
        {
            // A change of the bot's rights is neither an addition nor a removal.
            return;
        }

        Task recording = change.IsMember
            ? RecordAdditionAsync(change, events, cancellationToken)
            : RecordRemovalAsync(change, events, cancellationToken);
        await recording;
    }

    private async Task RecordAdditionAsync(
        BotMembershipChange change, List<IDomainEvent> events, CancellationToken cancellationToken)
    {
        ChatRegistry registry = _directory.Registry;
        var addition = new BotAddition(change.ChatId, change.ChatTitle, change.ChangedBy, change.At);
        Registration registration = registry.Register(addition, _administrators.Current, _rules.FolderNameLimit);
        events.AddRange(registry.DequeueEvents());
        if (registration.Chat is not { } chat)
        {
            LogAdditionRefused(change.ChatId.Value, change.ChangedBy?.Value, change.ChangedBy is null);
            return;
        }

        if (registration.Outcome != RegistrationOutcome.AlreadyActive)
        {
            await _directory.SaveAsync(cancellationToken);
        }

        // Also when the chat is already active: a retry after a crash completes the line the first run did not write.
        ArchiveEntry started = ArchiveEntry.BotStatus(change.ChatId, change.At, ServiceNotice.BotAdded());
        Append(chat.Folder, started);
    }

    private Task RecordRemovalAsync(
        BotMembershipChange change, List<IDomainEvent> events, CancellationToken cancellationToken) =>
        _directory.Registry.Find(change.ChatId) is { } chat
            ? StopAsync(chat, ArchivingStop.RemovedBy(change.ChangedBy, change.ChangedByName, change.At), events, cancellationToken)
            : Task.CompletedTask;

    /// <summary>A chat that stopped in the meantime, by an update of this very batch, is not stopped twice.</summary>
    private Task RecordLossAsync(ChatLost lost, List<IDomainEvent> events, CancellationToken cancellationToken) =>
        _directory.Registry.FindActive(lost.ChatId) is { } chat
            ? StopAsync(chat, ArchivingStop.Found(lost.Reason, lost.At), events, cancellationToken)
            : Task.CompletedTask;

    /// <summary>
    /// The stop line, and every message before it in this batch, is on disk before the registry
    /// says "stopped". Whatever interrupts this, the chat is then still active and the next
    /// attempt completes the rest; the other order would leave a stopped chat without its line,
    /// and a retry would skip the messages of a chat it finds stopped.
    /// </summary>
    private async Task StopAsync(
        ArchivedChat chat, ArchivingStop stop, List<IDomainEvent> events, CancellationToken cancellationToken)
    {
        ChatRegistry registry = _directory.Registry;
        ArchiveEntry stopped = ArchiveEntry.BotStatus(chat.ChatId, stop.At, ServiceNotice.BotRemoved());
        Append(chat.Folder, stopped);
        _outbox.Flush();
        if (registry.MarkRemoved(chat.ChatId, stop))
        {
            await _directory.SaveAsync(cancellationToken);
            events.AddRange(registry.DequeueEvents());
        }
    }

    /// <summary>
    /// The whole cost of one entry: one line written to the end of the queue of its chat. No read
    /// and no search for a repeat, which only a redelivered batch can bring; the key in the line
    /// is there for the reader of the archive to drop it.
    /// </summary>
    private void Append(FolderName folder, ArchiveEntry entry)
    {
        _outbox.Append(folder, ArchiveMonth.Of(entry.OccurredAt, _rules.Zone), entry, _clock.GetUtcNow());
        _appended++;
        LogReceived(entry.Key.Value, folder.Value);
    }

    /// <summary>Delivery starts at once instead of at its next look: the queue is meant to be empty.</summary>
    private void WakeDelivery()
    {
        if (_appended > 0)
        {
            _appended = 0;
            _signals.Archive.Notify(_clock.GetUtcNow());
        }
    }

    private async Task DispatchAsync(List<IDomainEvent> events, CancellationToken cancellationToken)
    {
        if (events.Count == 0)
        {
            return;
        }

        int failures = await _dispatcher.DispatchAsync(events, cancellationToken);
        Task reporting = failures > 0
            ? _incidents.ReportAsync(HandlerFailing, $"{failures}", cancellationToken)
            : _incidents.ClearAsync(HandlerFailing, cancellationToken);
        await reporting;
    }

    private static IncidentKey Unregistered(ChatId chat) => new(IncidentKind.UnregisteredChat, chat.ToString());

    [LoggerMessage(EventId = 1200, EventName = "InactiveChatSkipped", Level = LogLevel.Information,
        Message = "Update from inactive chat {ChatId} of folder {Folder} is not archived")]
    private partial void LogInactiveChatSkipped(string folder, long chatId);

    [LoggerMessage(EventId = 1201, EventName = "EntryReceived", Level = LogLevel.Information,
        Message = "Entry {EntryKey} received and queued for {Folder}")]
    private partial void LogReceived(string entryKey, string folder);

    [LoggerMessage(EventId = 1202, EventName = "AdditionRefused", Level = LogLevel.Warning,
        Message = "Bot was added to chat {ChatId} by {UserId} without the right (anonymous: {IsAnonymous}); leaving")]
    private partial void LogAdditionRefused(long chatId, long? userId, bool isAnonymous);
}
