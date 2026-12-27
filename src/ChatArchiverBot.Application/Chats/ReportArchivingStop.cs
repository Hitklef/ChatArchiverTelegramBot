using ChatArchiverBot.Application.Events;
using ChatArchiverBot.Application.Monitoring;
using ChatArchiverBot.Domain;
using ChatArchiverBot.Domain.Chats;
using Microsoft.Extensions.Logging;

namespace ChatArchiverBot.Application.Chats;

/// <summary>
/// Says why the archiving of a chat stopped: always in the log, and to the administrators unless
/// the one who added the bot took it out again, which is their own doing and no news to them.
/// </summary>
public sealed partial class ReportArchivingStop : IEventReaction
{
    private readonly IAdminNotifier _notifier;
    private readonly TimeZoneInfo _zone;
    private readonly ILogger<ReportArchivingStop> _logger;

    public ReportArchivingStop(IAdminNotifier notifier, TimeZoneInfo zone, ILogger<ReportArchivingStop> logger)
    {
        _notifier = notifier;
        _zone = zone;
        _logger = logger;
    }

    public async Task HandleAsync(IDomainEvent domainEvent, CancellationToken cancellationToken)
    {
        if (domainEvent is not BotRemovedFromChat stopped)
        {
            return;
        }

        ArchivingStop stop = stopped.Stop;
        LogStopped(stopped.ChatId.Value, stopped.Folder.Value, stop.Reason, stop.By?.Value, stop.ByName, stop.At);
        if (stop.Reason == StopReason.RemovedByAdder)
        {
            return;
        }

        if (!await _notifier.SendAsync(StopNoticeText.For(stopped, _zone), cancellationToken))
        {
            LogNoticeNotDelivered(stopped.ChatId.Value, stop.Reason);
        }
    }

    [LoggerMessage(EventId = 1300, EventName = "ArchivingStopped", Level = LogLevel.Information,
        Message = "Archiving of chat {ChatId} in folder {Folder} stopped: {Reason}, by user {UserId} ({UserName}) at {At}")]
    private partial void LogStopped(long chatId, string folder, StopReason reason, long? userId, string? userName, DateTimeOffset at);

    [LoggerMessage(EventId = 1301, EventName = "StopNoticeNotDelivered", Level = LogLevel.Warning,
        Message = "No administrator received the notice that archiving of chat {ChatId} stopped ({Reason})")]
    private partial void LogNoticeNotDelivered(long chatId, StopReason reason);
}
