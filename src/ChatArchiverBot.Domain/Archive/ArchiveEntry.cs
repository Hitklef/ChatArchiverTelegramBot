using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Domain.Archive;

/// <summary>
/// One immutable record of a chat event. It never changes after it is written: an edit of a
/// message is a new entry.
/// </summary>
public sealed record ArchiveEntry
{
    private ArchiveEntry(EntryEvent kind, ChatId chatId, DateTimeOffset date, EntryKey key)
    {
        Event = kind;
        ChatId = chatId;
        Date = date;
        Key = key;
    }

    public EntryEvent Event { get; }

    public ChatId ChatId { get; }

    /// <summary>Time of the message by Telegram. For an edit this is the time of the original message.</summary>
    public DateTimeOffset Date { get; }

    public EntryKey Key { get; }

    public MessageId? MessageId { get; private init; }

    public DateTimeOffset? EditDate { get; private init; }

    public Sender? From { get; private init; }

    public int? ThreadId { get; private init; }

    public MessageContent? Content { get; private init; }

    public ServiceNotice? Service { get; private init; }

    /// <summary>The moment that decides the month the entry belongs to.</summary>
    public DateTimeOffset OccurredAt => EditDate ?? Date;

    public static ArchiveEntry Message(
        ChatId chat, MessageId message, DateTimeOffset date, Sender? from, MessageContent content) =>
        new(EntryEvent.Message, chat, date, EntryKey.ForMessage(chat, message))
        {
            MessageId = message,
            From = from,
            Content = content,
        };

    public static ArchiveEntry Edit(
        ChatId chat, MessageId message, DateTimeOffset date, DateTimeOffset editedAt, Sender? from, MessageContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return new(EntryEvent.Edit, chat, date, EntryKey.ForEdit(chat, message, editedAt, content.Text))
        {
            MessageId = message,
            EditDate = editedAt,
            From = from,
            Content = content,
        };
    }

    /// <summary>A service message of Telegram: it has its own message number.</summary>
    public static ArchiveEntry ServiceMessage(
        ChatId chat, MessageId message, DateTimeOffset date, Sender? from, ServiceNotice notice) =>
        new(EntryEvent.Service, chat, date, EntryKey.ForMessage(chat, message))
        {
            MessageId = message,
            From = from,
            Service = notice,
        };

    /// <summary>A change of the bot's own membership: Telegram gives it no message number.</summary>
    public static ArchiveEntry BotStatus(ChatId chat, DateTimeOffset date, ServiceNotice notice)
    {
        ArgumentNullException.ThrowIfNull(notice);
        return new(EntryEvent.Service, chat, date, EntryKey.ForBotStatus(chat, notice.Kind, date)) { Service = notice };
    }

    /// <summary>The group became a supergroup. Either of Telegram's two messages about it gives the same entry key.</summary>
    public static ArchiveEntry Migration(
        ChatId chat, MessageId? message, DateTimeOffset date, ChatId oldChat, ChatId newChat) =>
        new(EntryEvent.Service, chat, date, EntryKey.ForMigration(oldChat, newChat))
        {
            MessageId = message,
            Service = ServiceNotice.Migrated(oldChat, newChat),
        };

    public ArchiveEntry InThread(int? threadId) => this with { ThreadId = threadId };

    /// <summary>The same entry with the place of its file in the folder of the chat.</summary>
    public ArchiveEntry StoredAt(string path) => Content is null ? this : this with { Content = Content.StoredAt(path) };
}
