namespace ChatArchiverBot.Domain.Chats;

/// <summary><see cref="AttemptedBy"/> is null when the bot was added anonymously.</summary>
public sealed record UnauthorizedAddAttempted(ChatId ChatId, string Title, UserId? AttemptedBy, DateTimeOffset At)
    : IDomainEvent;
