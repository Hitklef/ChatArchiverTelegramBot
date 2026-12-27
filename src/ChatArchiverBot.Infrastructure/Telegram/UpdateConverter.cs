using ChatArchiverBot.Application.Administration;
using ChatArchiverBot.Application.Archiving;
using ChatArchiverBot.Domain.Archive;
using ChatArchiverBot.Domain.Chats;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using ChatId = ChatArchiverBot.Domain.Chats.ChatId;
using MessageId = ChatArchiverBot.Domain.Archive.MessageId;
using SharedUser = ChatArchiverBot.Application.Administration.SharedUser;

namespace ChatArchiverBot.Infrastructure.Telegram;

/// <summary>
/// Turns a Telegram update into what the scenarios understand. Types of the Telegram library do
/// not leave this folder. A private chat gives a message for the administration, never an entry of
/// the archive; channels are ignored.
/// </summary>
public static class UpdateConverter
{
    /// <summary>Each reader recognises one kind of service message; the first match wins.</summary>
    private static readonly Func<Message, ServiceNotice?>[] Notices =
    [
        message => message.NewChatMembers is { Length: > 0 } joined ? ServiceNotice.MembersJoined([.. joined.Select(MessageParts.NameOf)]) : null,
        message => message.LeftChatMember is { } left ? ServiceNotice.MemberLeft(MessageParts.NameOf(left)) : null,
        message => message.PinnedMessage is null ? null : ServiceNotice.Pinned(),
        message => message.NewChatTitle is { } title ? ServiceNotice.NewTitle(title) : null,
    ];

    /// <summary>Returns null for an update the archive has no use for.</summary>
    public static IncomingUpdate? Convert(Update update)
    {
        ArgumentNullException.ThrowIfNull(update);
        return update switch
        {
            { MyChatMember: { } change } when IsGroup(change.Chat) => Membership(change),
            { Message: { } message } when IsGroup(message.Chat) => new GroupEntry(TitleOf(message.Chat), EntryOf(message)),
            { EditedMessage: { } edited } when IsGroup(edited.Chat) => new GroupEntry(TitleOf(edited.Chat), EditOf(edited)),
            { Message: { Chat.Type: ChatType.Private, From: { IsBot: false } sender } written } => Private(written, sender),
            _ => null,
        };
    }

    private static PrivateMessage Private(Message message, User sender) =>
        new(new UserId(sender.Id), MessageParts.NameOf(sender), message.Text, SharedOf(message.UsersShared));

    private static SharedUser? SharedOf(UsersShared? shared) =>
        shared is { Users: [{ } chosen, ..] }
            ? new SharedUser(shared.RequestId, new UserId(chosen.UserId), NameOf(chosen))
            : null;

    private static string? NameOf(global::Telegram.Bot.Types.SharedUser chosen)
    {
        string name = $"{chosen.FirstName} {chosen.LastName}".Trim();
        return name.Length > 0 ? name : chosen.Username;
    }

    private static bool IsGroup(Chat chat) => chat.Type is ChatType.Group or ChatType.Supergroup;

    private static string TitleOf(Chat chat) => chat.Title ?? string.Empty;

    /// <summary>
    /// An anonymous administrator appears as a bot account that stands for the group. Nobody is
    /// named then, and the scenario treats the addition as one it cannot check.
    /// </summary>
    private static BotMembershipChange Membership(ChatMemberUpdated change) =>
        new(
            new ChatId(change.Chat.Id),
            TitleOf(change.Chat),
            change.From.IsBot ? null : new UserId(change.From.Id),
            change.From.IsBot ? null : MessageParts.NameOf(change.From),
            change.OldChatMember.IsInChat,
            change.NewChatMember.IsInChat,
            MessageParts.Instant(change.Date));

    private static ArchiveEntry EntryOf(Message message)
    {
        var chat = new ChatId(message.Chat.Id);
        var id = new MessageId(message.Id);
        DateTimeOffset date = MessageParts.Instant(message.Date);
        ArchiveEntry entry = MigrationOf(message, chat, id, date)
            ?? ServiceOf(message, chat, id, date)
            ?? ArchiveEntry.Message(chat, id, date, MessageParts.SenderOf(message), MessageContents.Of(message));
        return entry.InThread(MessageParts.ThreadOf(message));
    }

    private static ArchiveEntry EditOf(Message message) =>
        ArchiveEntry.Edit(
            new ChatId(message.Chat.Id),
            new MessageId(message.Id),
            MessageParts.Instant(message.Date),
            MessageParts.Instant(message.EditDate ?? message.Date),
            MessageParts.SenderOf(message),
            MessageContents.Of(message)).InThread(MessageParts.ThreadOf(message));

    /// <summary>Both halves of the move to a supergroup name the same pair of chats, whichever arrives first.</summary>
    private static ArchiveEntry? MigrationOf(Message message, ChatId chat, MessageId id, DateTimeOffset date)
    {
        if (message.MigrateToChatId is { } newChat)
        {
            return ArchiveEntry.Migration(chat, id, date, chat, new ChatId(newChat));
        }

        return message.MigrateFromChatId is { } oldChat ? ArchiveEntry.Migration(chat, id, date, new ChatId(oldChat), chat) : null;
    }

    private static ArchiveEntry? ServiceOf(Message message, ChatId chat, MessageId id, DateTimeOffset date)
    {
        ServiceNotice? notice = Notices.Select(read => read(message)).FirstOrDefault(found => found is not null);
        return notice is null ? null : ArchiveEntry.ServiceMessage(chat, id, date, MessageParts.SenderOf(message), notice);
    }
}
