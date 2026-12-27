using System.Text.Json;
using ChatArchiverBot.Domain.Archive;
using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Infrastructure.Files;

/// <summary>Reads a jsonl line back into an entry. A line that cannot be read is a damaged line, not an error.</summary>
public static class EntryLineReader
{
    /// <summary>Returns null for a damaged line, for example the unfinished tail a crash left behind.</summary>
    public static StoredEntry? TryRead(ReadOnlyMemory<byte> line)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(line);
            return Read(document.RootElement);
        }
        catch (Exception exception) when (IsDamage(exception))
        {
            return null;
        }
    }

    private static bool IsDamage(Exception exception) =>
        exception is JsonException or FormatException or InvalidOperationException or KeyNotFoundException or ArgumentException;

    private static StoredEntry Read(JsonElement root)
    {
        var chat = new ChatId(root.Number("chat_id").Required("chat_id"));
        DateTimeOffset date = root.Instant("date").Required("date");
        MessageId? message = root.Number("msg_id") is { } number ? new MessageId(number) : null;
        Sender? from = ReadSender(root.Child("from"));
        ArchiveEntry entry = root.Text("event") switch
        {
            "message" => ArchiveEntry.Message(chat, message.Required("msg_id"), date, from, ReadContent(root)),
            "edit" => ArchiveEntry.Edit(
                chat, message.Required("msg_id"), date, root.Instant("edit_date").Required("edit_date"), from, ReadContent(root)),
            "service" => ReadService(root, chat, message, date, from),
            _ => throw new FormatException("Unknown event."),
        };
        return new StoredEntry(entry.InThread((int?)root.Number("thread_id")), root.Instant("saved_at").Required("saved_at"));
    }

    private static Sender? ReadSender(JsonElement? from) =>
        from is { } sender
            ? new Sender(new UserId(sender.Number("id").Required("id")), sender.Text("name").Required("name"), sender.Text("username"))
            : null;

    private static ArchiveEntry ReadService(JsonElement root, ChatId chat, MessageId? message, DateTimeOffset date, Sender? from)
    {
        JsonElement service = root.Child("service").Required("service");
        ServiceKind kind = EntryNames.ServiceKindOf(service.Text("kind"));
        return kind switch
        {
            ServiceKind.Migrated => ArchiveEntry.Migration(
                chat,
                message,
                date,
                new ChatId(service.Number("old_chat_id").Required("old_chat_id")),
                new ChatId(service.Number("new_chat_id").Required("new_chat_id"))),
            ServiceKind.BotAdded => ArchiveEntry.BotStatus(chat, date, ServiceNotice.BotAdded()),
            ServiceKind.BotRemoved => ArchiveEntry.BotStatus(chat, date, ServiceNotice.BotRemoved()),
            _ => ArchiveEntry.ServiceMessage(chat, message.Required("msg_id"), date, from, ReadNotice(kind, service)),
        };
    }

    private static ServiceNotice ReadNotice(ServiceKind kind, JsonElement service) => kind switch
    {
        ServiceKind.MemberJoined => ServiceNotice.MembersJoined(service.Strings("names")),
        ServiceKind.MemberLeft => ServiceNotice.MemberLeft(service.Strings("names")[0]),
        ServiceKind.NewTitle => ServiceNotice.NewTitle(service.Text("title").Required("title")),
        _ => ServiceNotice.Pinned(),
    };

    private static MessageContent ReadContent(JsonElement root)
    {
        MessageKind kind = EntryNames.MessageKindOf(root.Text("type"));
        MessageContent content = kind switch
        {
            MessageKind.Text => MessageContent.OfText(root.Text("text") ?? string.Empty, ReadLinks(root)),
            MessageKind.Sticker => MessageContent.OfSticker(root.Child("sticker")?.Text("emoji"), ReadFile(root)),
            MessageKind.Location => MessageContent.OfLocation(ReadLocation(root.Child("location").Required("location"))),
            MessageKind.Contact => MessageContent.OfContact(ReadContact(root.Child("contact").Required("contact"))),
            MessageKind.Poll => MessageContent.OfPoll(ReadPoll(root.Child("poll").Required("poll"))),
            MessageKind.Other => MessageContent.OfOther(root.Text("other_kind") ?? string.Empty),
            _ => MessageContent.OfAttachment(kind, ReadFile(root), root.Text("text"), ReadLinks(root)),
        };
        return content
            .InReplyTo(ReadReply(root.Child("reply_to")))
            .ForwardedFrom(root.Text("forward_from") is { } origin ? new ForwardOrigin(origin) : null)
            .InAlbum(root.Text("media_group"));
    }

    private static IReadOnlyList<TextLink> ReadLinks(JsonElement root) =>
        root.Child("entities") is { } entities ? [.. entities.EnumerateArray().Select(ReadLink)] : [];

    private static TextLink ReadLink(JsonElement link) =>
        new((int)link.Number("offset").Required("offset"), (int)link.Number("length").Required("length"), link.Text("url").Required("url"));

    private static ReplyReference? ReadReply(JsonElement? reply) =>
        reply is { } replied
            ? new ReplyReference(
                new MessageId(replied.Number("msg_id").Required("msg_id")), replied.Instant("date"), replied.Text("from"), replied.Text("snippet"))
            : null;

    private static AttachedFile ReadFile(JsonElement root)
    {
        JsonElement file = root.Child("file").Required("file");
        return new AttachedFile(
            file.Text("orig_name"),
            file.Text("mime"),
            file.Number("size"),
            file.Text("tg_unique_id").Required("tg_unique_id"),
            file.Text("tg_file_id").Required("tg_file_id"))
        {
            Path = file.Text("path"),
        };
    }

    private static GeoPoint ReadLocation(JsonElement location) =>
        new(location.GetProperty("lat").GetDouble(), location.GetProperty("lon").GetDouble());

    private static ContactCard ReadContact(JsonElement contact) =>
        new(contact.Text("name").Required("name"), contact.Text("phone").Required("phone"));

    private static PollSummary ReadPoll(JsonElement poll) => new(poll.Text("question").Required("question"), poll.Strings("options"));
}
