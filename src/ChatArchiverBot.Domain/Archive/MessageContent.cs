namespace ChatArchiverBot.Domain.Archive;

/// <summary>
/// What a message carries. Each kind is created by its own method, which asks for exactly the
/// parts that kind needs.
/// </summary>
public sealed record MessageContent
{
    private MessageContent(MessageKind kind)
    {
        Kind = kind;
    }

    public MessageKind Kind { get; }

    /// <summary>The text of a text message or the caption of an attachment.</summary>
    public string? Text { get; private init; }

    public IReadOnlyList<TextLink> Links { get; private init; } = [];

    public AttachedFile? File { get; private init; }

    public GeoPoint? Location { get; private init; }

    public ContactCard? Contact { get; private init; }

    public PollSummary? Poll { get; private init; }

    public string? StickerEmoji { get; private init; }

    /// <summary>Telegram's name of a kind this version does not know.</summary>
    public string? OtherKind { get; private init; }

    public ReplyReference? Reply { get; private init; }

    public ForwardOrigin? Forward { get; private init; }

    public string? MediaGroup { get; private init; }

    public static MessageContent OfText(string text, IReadOnlyList<TextLink> links) =>
        new(MessageKind.Text) { Text = text, Links = links };

    public static MessageContent OfAttachment(MessageKind kind, AttachedFile file, string? caption, IReadOnlyList<TextLink> links) =>
        new(kind) { File = file, Text = caption, Links = links };

    public static MessageContent OfSticker(string? emoji, AttachedFile file) =>
        new(MessageKind.Sticker) { StickerEmoji = emoji, File = file };

    public static MessageContent OfLocation(GeoPoint location) => new(MessageKind.Location) { Location = location };

    public static MessageContent OfContact(ContactCard contact) => new(MessageKind.Contact) { Contact = contact };

    public static MessageContent OfPoll(PollSummary poll) => new(MessageKind.Poll) { Poll = poll };

    public static MessageContent OfOther(string kindName) => new(MessageKind.Other) { OtherKind = kindName };

    public MessageContent InReplyTo(ReplyReference? reply) => this with { Reply = reply };

    public MessageContent ForwardedFrom(ForwardOrigin? origin) => this with { Forward = origin };

    /// <summary>The same content with the place of its file. Content without a file stays as it is.</summary>
    public MessageContent StoredAt(string path) => File is null ? this : this with { File = File with { Path = path } };

    public MessageContent InAlbum(string? mediaGroup) => this with { MediaGroup = mediaGroup };
}
