namespace ChatArchiverBot.Domain.Chats;

/// <summary>
/// All chats the bot archives. Guarantees: only an administrator registers a chat, every chat has
/// its own folder, the folder never changes, one Telegram number belongs to at most one chat.
/// </summary>
public sealed class ChatRegistry : AggregateRoot
{
    private readonly List<ArchivedChat> _chats = [];

    public IReadOnlyList<ArchivedChat> Chats => _chats;

    /// <summary>Rebuilds the registry from stored state; throws when the state breaks a guarantee.</summary>
    public static ChatRegistry Restore(IEnumerable<ArchivedChatState> states)
    {
        ArgumentNullException.ThrowIfNull(states);
        var registry = new ChatRegistry();
        foreach (ArchivedChatState state in states)
        {
            registry.AddRestored(state);
        }

        return registry;
    }

    public Registration Register(BotAddition addition, Administrators administrators, int folderNameLimit)
    {
        ArgumentNullException.ThrowIfNull(addition);
        ArgumentNullException.ThrowIfNull(administrators);

        ArchivedChat? existing = Find(addition.ChatId);
        if (existing is { IsActive: true })
        {
            return new Registration(RegistrationOutcome.AlreadyActive, existing);
        }

        if (AuthorizedAdder(addition, administrators) is not { } addedBy)
        {
            Raise(new UnauthorizedAddAttempted(addition.ChatId, addition.Title, addition.AddedBy, addition.At));
            return new Registration(RegistrationOutcome.Refused, null);
        }

        return existing is null
            ? RegisterNew(addition, addedBy, folderNameLimit)
            : Reactivate(existing, addition, addedBy);
    }

    public bool Rename(ChatId chatId, string newTitle)
    {
        ArchivedChat? chat = FindActive(chatId);
        if (chat is null || chat.Title == newTitle)
        {
            return false;
        }

        chat.Rename(newTitle);
        Raise(new ChatRenamed(chat.Folder, chatId, newTitle));
        return true;
    }

    /// <summary>The group became a supergroup. Does nothing when the change is already recorded.</summary>
    public bool Migrate(ChatId oldChatId, ChatId newChatId)
    {
        ArchivedChat? chat = _chats.Find(candidate => candidate.ChatId == oldChatId);
        if (chat is null || Find(newChatId) is not null)
        {
            return false;
        }

        chat.MoveTo(newChatId);
        Raise(new ChatMigrated(chat.Folder, oldChatId, newChatId));
        return true;
    }

    public bool MarkRemoved(ChatId chatId, ArchivingStop stop)
    {
        ArgumentNullException.ThrowIfNull(stop);
        ArchivedChat? chat = FindActive(chatId);
        if (chat is null)
        {
            return false;
        }

        chat.Deactivate();
        Raise(new BotRemovedFromChat(chat.Folder, chatId, chat.Title, stop.In(chat)));
        return true;
    }

    public ArchivedChat? FindActive(ChatId chatId) =>
        _chats.Find(chat => chat.IsActive && chat.ChatId == chatId);

    /// <summary>Finds a chat by its current or an earlier number, active or not.</summary>
    public ArchivedChat? Find(ChatId chatId) => _chats.Find(chat => chat.Knows(chatId));

    /// <summary>The person who added the bot, when Telegram names one and the person is an administrator.</summary>
    private static UserId? AuthorizedAdder(BotAddition addition, Administrators administrators) =>
        addition.AddedBy is { } addedBy && administrators.Contains(addedBy) ? addedBy : null;

    private Registration RegisterNew(BotAddition addition, UserId addedBy, int folderNameLimit)
    {
        FolderName folder = FreeFolder(FolderName.From(addition.Title, folderNameLimit), folderNameLimit);
        var chat = new ArchivedChat(
            new ArchivedChatState(folder, addition.ChatId, [], addition.Title, addedBy, addition.At, IsActive: true));
        _chats.Add(chat);
        Raise(new ChatRegistered(folder, addition.ChatId, addition.Title, addedBy, addition.At, IsReactivation: false));
        return new Registration(RegistrationOutcome.Registered, chat);
    }

    private Registration Reactivate(ArchivedChat chat, BotAddition addition, UserId addedBy)
    {
        chat.Reactivate(addition, addedBy);
        Raise(new ChatRegistered(chat.Folder, chat.ChatId, chat.Title, addedBy, addition.At, IsReactivation: true));
        return new Registration(RegistrationOutcome.Reactivated, chat);
    }

    private FolderName FreeFolder(FolderName wanted, int folderNameLimit)
    {
        FolderName candidate = wanted;
        for (int number = 2; IsTaken(candidate); number++)
        {
            candidate = wanted.WithNumber(number, folderNameLimit);
        }

        return candidate;
    }

    private bool IsTaken(FolderName folder) => _chats.Exists(chat => chat.Folder.Equals(folder));

    private void AddRestored(ArchivedChatState state)
    {
        if (IsTaken(state.Folder) || KnownNumbers(state).Any(number => Find(number) is not null))
        {
            throw new ArgumentException($"Chat registry state repeats folder '{state.Folder}' or one of its chat numbers.");
        }

        _chats.Add(new ArchivedChat(state));
    }

    private static IEnumerable<ChatId> KnownNumbers(ArchivedChatState state) =>
        state.PreviousChatIds.Append(state.ChatId);
}
