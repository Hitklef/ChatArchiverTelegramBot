namespace ChatArchiverBot.Domain.Chats;

/// <summary>The bot was added to a chat. <see cref="AddedBy"/> is null when Telegram does not name a person.</summary>
public sealed record BotAddition(ChatId ChatId, string Title, UserId? AddedBy, DateTimeOffset At);
