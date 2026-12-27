namespace ChatArchiverBot.Domain.Chats;

public sealed record ChatMigrated(FolderName Folder, ChatId OldChatId, ChatId NewChatId) : IDomainEvent;
