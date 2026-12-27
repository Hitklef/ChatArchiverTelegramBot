namespace ChatArchiverBot.Domain.Chats;

/// <summary>
/// A chat of one object. Its identity is the folder: the Telegram number changes when the group
/// becomes a supergroup, the folder never changes.
/// </summary>
public sealed class ArchivedChat
{
    private readonly List<ChatId> _previousChatIds;

    internal ArchivedChat(ArchivedChatState state)
    {
        Folder = state.Folder;
        ChatId = state.ChatId;
        _previousChatIds = [.. state.PreviousChatIds];
        Title = state.Title;
        AddedBy = state.AddedBy;
        AddedAt = state.AddedAt;
        IsActive = state.IsActive;
    }

    public FolderName Folder { get; }

    public ChatId ChatId { get; private set; }

    public IReadOnlyList<ChatId> PreviousChatIds => _previousChatIds;

    public string Title { get; private set; }

    public UserId AddedBy { get; private set; }

    public DateTimeOffset AddedAt { get; private set; }

    public bool IsActive { get; private set; }

    /// <summary>True when the number is the current or an earlier number of this chat.</summary>
    public bool Knows(ChatId chatId) => ChatId == chatId || _previousChatIds.Contains(chatId);

    /// <summary>
    /// Which run of message numbers the chat number stands for: 1 for the first number of the chat, one more
    /// after each migration. Message numbers start again with every new chat number.
    /// </summary>
    public int NumberingOf(ChatId chatId)
    {
        int earlier = _previousChatIds.IndexOf(chatId);
        return earlier >= 0 ? earlier + 1 : _previousChatIds.Count + 1;
    }

    public ArchivedChatState ToState() =>
        new(Folder, ChatId, [.. _previousChatIds], Title, AddedBy, AddedAt, IsActive);

    internal void Rename(string title) => Title = title;

    internal void MoveTo(ChatId newChatId)
    {
        _previousChatIds.Add(ChatId);
        ChatId = newChatId;
    }

    internal void Deactivate() => IsActive = false;

    internal void Reactivate(BotAddition addition, UserId addedBy)
    {
        IsActive = true;
        Title = addition.Title;
        AddedBy = addedBy;
        AddedAt = addition.At;
    }
}
