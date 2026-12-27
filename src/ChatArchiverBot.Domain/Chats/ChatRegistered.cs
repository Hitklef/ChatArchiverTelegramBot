namespace ChatArchiverBot.Domain.Chats;

public sealed record ChatRegistered(
    FolderName Folder,
    ChatId ChatId,
    string Title,
    UserId AddedBy,
    DateTimeOffset At,
    bool IsReactivation) : IDomainEvent;
