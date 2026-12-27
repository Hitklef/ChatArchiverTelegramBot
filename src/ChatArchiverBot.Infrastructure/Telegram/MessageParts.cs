using ChatArchiverBot.Domain.Archive;
using ChatArchiverBot.Domain.Chats;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using MessageId = ChatArchiverBot.Domain.Archive.MessageId;

namespace ChatArchiverBot.Infrastructure.Telegram;

/// <summary>The parts of a Telegram message that do not depend on what kind of message it is.</summary>
internal static class MessageParts
{
    public static string NameOf(User user) => $"{user.FirstName} {user.LastName}".Trim();

    /// <summary>A message written in the name of a group or a channel has that chat as its author.</summary>
    public static Sender? SenderOf(Message message)
    {
        if (message.SenderChat is { } chat)
        {
            return new Sender(new UserId(chat.Id), chat.Title ?? chat.Username ?? string.Empty, chat.Username);
        }

        return message.From is { } user ? new Sender(new UserId(user.Id), NameOf(user), user.Username) : null;
    }

    public static ReplyReference? ReplyOf(Message message)
    {
        if (message.ReplyToMessage is not { } replied)
        {
            return null;
        }

        return new ReplyReference(
            new MessageId(replied.Id),
            Instant(replied.Date),
            SenderOf(replied)?.Name,
            ReplyReference.SnippetOf(replied.Text ?? replied.Caption));
    }

    public static ForwardOrigin? ForwardOf(Message message) => message.ForwardOrigin switch
    {
        MessageOriginUser user => new ForwardOrigin(NameOf(user.SenderUser)),
        MessageOriginHiddenUser hidden => new ForwardOrigin(hidden.SenderUserName),
        MessageOriginChat chat => new ForwardOrigin(chat.SenderChat.Title ?? string.Empty),
        MessageOriginChannel channel => new ForwardOrigin(channel.Chat.Title ?? string.Empty),
        _ => null,
    };

    /// <summary>Only hidden links are kept: every other entity is visible in the text itself.</summary>
    public static IReadOnlyList<TextLink> LinksOf(MessageEntity[]? entities) =>
        [.. (entities ?? []).Where(IsHiddenLink).Select(entity => new TextLink(entity.Offset, entity.Length, entity.Url!))];

    public static int? ThreadOf(Message message) => message.IsTopicMessage ? message.MessageThreadId : null;

    public static DateTimeOffset Instant(DateTime utc) => new(DateTime.SpecifyKind(utc, DateTimeKind.Utc));

    private static bool IsHiddenLink(MessageEntity entity) => entity.Type == MessageEntityType.TextLink && entity.Url is not null;
}
