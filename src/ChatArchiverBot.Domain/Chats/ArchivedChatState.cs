namespace ChatArchiverBot.Domain.Chats;

/// <summary>Stored state of one chat, used to restore the registry.</summary>
public sealed record ArchivedChatState(
    FolderName Folder,
    ChatId ChatId,
    IReadOnlyList<ChatId> PreviousChatIds,
    string Title,
    UserId AddedBy,
    DateTimeOffset AddedAt,
    bool IsActive);
