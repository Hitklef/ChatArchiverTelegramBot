namespace ChatArchiverBot.Domain.Chats;

/// <summary>The archiving of a chat stopped: the bot was removed, or the chat is gone.</summary>
public sealed record BotRemovedFromChat(FolderName Folder, ChatId ChatId, string Title, ArchivingStop Stop) : IDomainEvent;
