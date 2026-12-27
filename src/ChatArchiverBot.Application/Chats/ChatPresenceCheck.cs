using ChatArchiverBot.Application.Archiving;
using ChatArchiverBot.Application.Monitoring;
using ChatArchiverBot.Domain.Chats;
using Microsoft.Extensions.Logging;

namespace ChatArchiverBot.Application.Chats;

/// <summary>
/// Telegram sends no update when a chat is deleted, and an update about a removal can be lost.
/// So from time to time every archived chat is asked about. One answer proves nothing: only the
/// same answer twice in a row counts, because a chat that is stopped by mistake loses messages.
/// </summary>
public sealed partial class ChatPresenceCheck
{
    private readonly ChatDirectory _directory;
    private readonly IChatGateway _gateway;
    private readonly IAdminNotifier _notifier;
    private readonly TimeZoneInfo _zone;
    private readonly TimeProvider _clock;
    private readonly TimeSpan _period;
    private readonly int _chatsPerLook;
    private readonly ILogger<ChatPresenceCheck> _logger;
    private readonly Dictionary<ChatId, Suspicion> _suspected = [];
    private readonly HashSet<ChatId> _toldUnavailable = [];
    private readonly Queue<ChatId> _waiting = new();
    private DateTimeOffset? _roundStartedAt;

    /// <param name="chatsPerLook">
    /// How many chats one call asks about. The polling task waits for these answers before it
    /// writes the updates it holds, so a round over many chats is spread over many calls.
    /// </param>
    public ChatPresenceCheck(
        ChatDirectory directory,
        IChatGateway gateway,
        IAdminNotifier notifier,
        TimeZoneInfo zone,
        TimeProvider clock,
        TimeSpan period,
        int chatsPerLook,
        ILogger<ChatPresenceCheck> logger)
    {
        _directory = directory;
        _gateway = gateway;
        _notifier = notifier;
        _zone = zone;
        _clock = clock;
        _period = period;
        _chatsPerLook = chatsPerLook;
        _logger = logger;
    }

    /// <summary>
    /// The chats found gone, for the update path to stop. A finding is repeated at the next round
    /// for as long as the chat stays active: a batch that could not be written loses nothing.
    /// Called from the polling task only, like everything that reads the registry.
    /// </summary>
    public async Task<IReadOnlyList<IncomingUpdate>> DueAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = _clock.GetUtcNow();
        StartRoundWhenDue(now);
        var lost = new List<IncomingUpdate>();
        for (int asked = 0; asked < _chatsPerLook && _waiting.TryDequeue(out ChatId next); asked++)
        {
            // Stopped since the round began: nothing to ask.
            if (_directory.Registry.FindActive(next) is { } chat)
            {
                await LookAsync(chat, now, lost, cancellationToken);
            }
        }

        return lost;
    }

    /// <summary>A new round begins a period after the previous one began, and not before that one is through.</summary>
    private void StartRoundWhenDue(DateTimeOffset now)
    {
        if (_waiting.Count > 0 || (_roundStartedAt is { } started && now - started < _period))
        {
            return;
        }

        _roundStartedAt = now;
        ChatRegistry registry = _directory.Registry;
        ForgetStopped(registry);
        foreach (ArchivedChat chat in registry.Chats.Where(chat => chat.IsActive))
        {
            _waiting.Enqueue(chat.ChatId);
        }
    }

    /// <summary>What was remembered about a chat that is stopped by now belongs to an archive that ended.</summary>
    private void ForgetStopped(ChatRegistry registry)
    {
        ChatId[] stopped = [.. _suspected.Keys.Union(_toldUnavailable).Where(chat => registry.FindActive(chat) is null)];
        foreach (ChatId chat in stopped)
        {
            _suspected.Remove(chat);
            _toldUnavailable.Remove(chat);
        }
    }

    private async Task LookAsync(ArchivedChat chat, DateTimeOffset now, List<IncomingUpdate> lost, CancellationToken cancellationToken)
    {
        ChatPresence presence = await _gateway.CheckAsync(chat.ChatId, cancellationToken);
        if (IsConfirmed(chat, presence))
        {
            await ReportAsync(chat, presence, now, lost, cancellationToken);
        }
    }

    /// <summary>
    /// True when this answer repeats the previous one for the same registration of the chat. A
    /// different bad answer starts the count again; an answer that the bot is there, or no usable
    /// answer, clears the suspicion.
    /// </summary>
    private bool IsConfirmed(ArchivedChat chat, ChatPresence presence)
    {
        if (presence is ChatPresence.Present or ChatPresence.Unknown)
        {
            _suspected.Remove(chat.ChatId);
            Forget(chat.ChatId, presence);
            return false;
        }

        var current = new Suspicion(presence, chat.AddedAt);
        bool repeated = _suspected.TryGetValue(chat.ChatId, out Suspicion before) && before == current;
        _suspected[chat.ChatId] = current;
        return repeated;
    }

    /// <summary>A chat that is back may be told about again when it goes missing the next time.</summary>
    private void Forget(ChatId chat, ChatPresence presence)
    {
        if (presence == ChatPresence.Present)
        {
            _toldUnavailable.Remove(chat);
        }
    }

    private Task ReportAsync(
        ArchivedChat chat, ChatPresence presence, DateTimeOffset now, List<IncomingUpdate> lost, CancellationToken cancellationToken)
    {
        if (presence == ChatPresence.Unavailable)
        {
            return TellUnavailableAsync(chat, now, cancellationToken);
        }

        // The suspicion stays: should the stop not reach the disk, the next round finds the chat still active and reports it again.
        StopReason reason = presence == ChatPresence.Deleted ? StopReason.ChatDeleted : StopReason.MembershipLost;
        lost.Add(new ChatLost(chat.ChatId, reason, now));
        return Task.CompletedTask;
    }

    /// <summary>Said once per disappearance, and again at the next look when nobody received it.</summary>
    private async Task TellUnavailableAsync(ArchivedChat chat, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (_toldUnavailable.Contains(chat.ChatId))
        {
            return;
        }

        LogUnavailable(chat.ChatId.Value, chat.Folder.Value);
        if (await _notifier.SendAsync(StopNoticeText.Unavailable(chat, now, _zone), cancellationToken))
        {
            _toldUnavailable.Add(chat.ChatId);
        }
    }

    [LoggerMessage(EventId = 1310, EventName = "ChatUnavailable", Level = LogLevel.Warning,
        Message = "Telegram does not find chat {ChatId} of folder {Folder}: possibly deleted; archiving is not stopped")]
    private partial void LogUnavailable(long chatId, string folder);
}
