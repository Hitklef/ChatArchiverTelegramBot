using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Application.Archiving;

/// <summary>
/// The bot's own status in a group changed. <see cref="ChangedBy"/> and <see cref="ChangedByName"/>
/// are null when Telegram names no person (an anonymous group administrator or a channel).
/// </summary>
public sealed record BotMembershipChange(
    ChatId ChatId,
    string ChatTitle,
    UserId? ChangedBy,
    string? ChangedByName,
    bool WasMember,
    bool IsMember,
    DateTimeOffset At) : IncomingUpdate;
