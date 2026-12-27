using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Application.Archiving;

/// <summary>
/// Not an update of Telegram: a look at an archived chat found it deleted, or the bot no longer
/// in it. It travels with the updates so that the registry is changed in one place only.
/// </summary>
public sealed record ChatLost(ChatId ChatId, StopReason Reason, DateTimeOffset At) : IncomingUpdate;
