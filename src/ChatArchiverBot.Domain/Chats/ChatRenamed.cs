namespace ChatArchiverBot.Domain.Chats;

public sealed record ChatRenamed(FolderName Folder, ChatId ChatId, string NewTitle) : IDomainEvent;
