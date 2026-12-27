using ChatArchiverBot.Domain.Archive;
using Telegram.Bot.Types;

namespace ChatArchiverBot.Infrastructure.Telegram;

/// <summary>What a Telegram message contains, in the words of the archive.</summary>
internal static class MessageContents
{
    /// <summary>
    /// The order matters: a GIF arrives with a document as well, and it is the GIF that counts.
    /// The first reader that recognises the message wins.
    /// </summary>
    private static readonly Func<Message, MessageContent?>[] Readers =
    [
        message => message.Animation is { } file ? Attachment(MessageKind.Animation, file, file.FileName, file.MimeType, message) : null,
        message => message.Document is { } file ? Attachment(MessageKind.Document, file, file.FileName, file.MimeType, message) : null,
        message => message.Photo is { Length: > 0 } sizes ? Attachment(MessageKind.Photo, sizes[^1], null, null, message) : null,
        message => message.Video is { } file ? Attachment(MessageKind.Video, file, file.FileName, file.MimeType, message) : null,
        message => message.Audio is { } file ? Attachment(MessageKind.Audio, file, file.FileName, file.MimeType, message) : null,
        message => message.Voice is { } file ? Attachment(MessageKind.Voice, file, null, file.MimeType, message) : null,
        message => message.VideoNote is { } file ? Attachment(MessageKind.VideoNote, file, null, null, message) : null,
        message => message.Sticker is { } sticker ? MessageContent.OfSticker(sticker.Emoji, FileOf(sticker, null, null)) : null,
        message => message.Location is { } place ? MessageContent.OfLocation(new GeoPoint(place.Latitude, place.Longitude)) : null,
        message => message.Contact is { } contact ? MessageContent.OfContact(CardOf(contact)) : null,
        message => message.Poll is { } poll ? MessageContent.OfPoll(new PollSummary(poll.Question, [.. poll.Options.Select(option => option.Text)])) : null,
        message => message.Text is { } text ? MessageContent.OfText(text, MessageParts.LinksOf(message.Entities)) : null,
    ];

    public static MessageContent Of(Message message)
    {
        MessageContent content = Readers.Select(read => read(message)).FirstOrDefault(found => found is not null)
            ?? MessageContent.OfOther(TypeName(message));
        return content
            .InReplyTo(MessageParts.ReplyOf(message))
            .ForwardedFrom(MessageParts.ForwardOf(message))
            .InAlbum(message.MediaGroupId);
    }

    /// <summary>The name Bot API gives the kind, such as <c>dice</c> or <c>video_chat_started</c>.</summary>
    private static string TypeName(Message message) =>
        string.Concat(message.Type.ToString().Select((letter, index) => Snake(letter, index)));

    private static string Snake(char letter, int index) =>
        char.IsUpper(letter) && index > 0 ? $"_{char.ToLowerInvariant(letter)}" : char.ToLowerInvariant(letter).ToString();

    private static MessageContent Attachment(MessageKind kind, FileBase file, string? name, string? mime, Message message) =>
        MessageContent.OfAttachment(kind, FileOf(file, name, mime), message.Caption, MessageParts.LinksOf(message.CaptionEntities));

    private static AttachedFile FileOf(FileBase file, string? name, string? mime) =>
        new(name, mime, file.FileSize, file.FileUniqueId, file.FileId);

    private static ContactCard CardOf(Contact contact) => new($"{contact.FirstName} {contact.LastName}".Trim(), contact.PhoneNumber);
}
