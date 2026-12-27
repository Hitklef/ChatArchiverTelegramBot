using System.Buffers;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using ChatArchiverBot.Domain.Archive;

namespace ChatArchiverBot.Infrastructure.Files;

/// <summary>Writes an entry as one jsonl line of format version 1, byte for byte the same every time.</summary>
public static class EntryLineWriter
{
    private const int FormatVersion = 1;
    private const byte LineEnd = (byte)'\n';

    // Cyrillic and emoji stay readable in the file instead of becoming \uXXXX.
    private static readonly JsonWriterOptions Options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static byte[] Write(ArchiveEntry entry, DateTimeOffset savedAt)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, Options))
        {
            writer.WriteStartObject();
            WriteHead(writer, entry);
            WriteContent(writer, entry.Content);
            WriteService(writer, entry.Service);
            writer.WriteString("saved_at", savedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
            writer.WriteEndObject();
        }

        buffer.Write([LineEnd]);
        return buffer.WrittenSpan.ToArray();
    }

    private static void WriteHead(Utf8JsonWriter writer, ArchiveEntry entry)
    {
        writer.WriteNumber("v", FormatVersion);

        // What tells this entry from every other one: a reader that meets the same key twice keeps one.
        writer.WriteString("key", entry.Key.Value);
        writer.WriteString("event", EntryNames.Of(entry.Event));
        writer.WriteNumber("chat_id", entry.ChatId.Value);
        WriteNumber(writer, "msg_id", entry.MessageId?.Value);
        writer.WriteString("date", Seconds(entry.Date));
        WriteText(writer, "edit_date", entry.EditDate is { } edited ? Seconds(edited) : null);
        WriteSender(writer, entry.From);
        WriteNumber(writer, "thread_id", entry.ThreadId);
    }

    private static void WriteSender(Utf8JsonWriter writer, Sender? sender)
    {
        if (sender is null)
        {
            return;
        }

        writer.WriteStartObject("from");
        writer.WriteNumber("id", sender.Id.Value);
        writer.WriteString("name", sender.Name);
        WriteText(writer, "username", sender.Username);
        writer.WriteEndObject();
    }

    private static void WriteContent(Utf8JsonWriter writer, MessageContent? content)
    {
        if (content is null)
        {
            return;
        }

        writer.WriteString("type", EntryNames.Of(content.Kind));
        WriteText(writer, "text", content.Text);
        WriteLinks(writer, content.Links);
        WriteReply(writer, content.Reply);
        WriteText(writer, "forward_from", content.Forward?.Name);
        WriteText(writer, "media_group", content.MediaGroup);
        WriteFile(writer, content.File);
        WriteDetails(writer, content);
    }

    private static void WriteLinks(Utf8JsonWriter writer, IReadOnlyList<TextLink> links)
    {
        if (links.Count == 0)
        {
            return;
        }

        writer.WriteStartArray("entities");
        foreach (TextLink link in links)
        {
            writer.WriteStartObject();
            writer.WriteString("type", "text_link");
            writer.WriteNumber("offset", link.Offset);
            writer.WriteNumber("length", link.Length);
            writer.WriteString("url", link.Url);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static void WriteReply(Utf8JsonWriter writer, ReplyReference? reply)
    {
        if (reply is null)
        {
            return;
        }

        writer.WriteStartObject("reply_to");
        writer.WriteNumber("msg_id", reply.MessageId.Value);
        WriteText(writer, "date", reply.Date is { } date ? Seconds(date) : null);
        WriteText(writer, "from", reply.SenderName);
        WriteText(writer, "snippet", reply.Snippet);
        writer.WriteEndObject();
    }

    private static void WriteFile(Utf8JsonWriter writer, AttachedFile? file)
    {
        if (file is null)
        {
            return;
        }

        writer.WriteStartObject("file");
        WriteText(writer, "orig_name", file.OriginalName);
        WriteText(writer, "mime", file.MimeType);
        WriteNumber(writer, "size", file.Size);
        writer.WriteString("tg_unique_id", file.UniqueId);
        writer.WriteString("tg_file_id", file.FileId);
        WriteText(writer, "path", file.Path);
        writer.WriteEndObject();
    }

    private static void WriteDetails(Utf8JsonWriter writer, MessageContent content)
    {
        WriteLocation(writer, content.Location);
        WriteContact(writer, content.Contact);
        WritePoll(writer, content.Poll);
        WriteSticker(writer, content);
        WriteText(writer, "other_kind", content.OtherKind);
    }

    private static void WriteLocation(Utf8JsonWriter writer, GeoPoint? location)
    {
        if (location is null)
        {
            return;
        }

        writer.WriteStartObject("location");
        writer.WriteNumber("lat", location.Latitude);
        writer.WriteNumber("lon", location.Longitude);
        writer.WriteEndObject();
    }

    private static void WriteContact(Utf8JsonWriter writer, ContactCard? contact)
    {
        if (contact is null)
        {
            return;
        }

        writer.WriteStartObject("contact");
        writer.WriteString("name", contact.Name);
        writer.WriteString("phone", contact.Phone);
        writer.WriteEndObject();
    }

    private static void WritePoll(Utf8JsonWriter writer, PollSummary? poll)
    {
        if (poll is null)
        {
            return;
        }

        writer.WriteStartObject("poll");
        writer.WriteString("question", poll.Question);
        WriteStrings(writer, "options", poll.Options);
        writer.WriteEndObject();
    }

    private static void WriteSticker(Utf8JsonWriter writer, MessageContent content)
    {
        if (content.Kind != MessageKind.Sticker)
        {
            return;
        }

        writer.WriteStartObject("sticker");
        WriteText(writer, "emoji", content.StickerEmoji);
        writer.WriteEndObject();
    }

    private static void WriteService(Utf8JsonWriter writer, ServiceNotice? notice)
    {
        if (notice is null)
        {
            return;
        }

        writer.WriteStartObject("service");
        writer.WriteString("kind", EntryNames.Of(notice.Kind));
        if (notice.Names.Count > 0)
        {
            WriteStrings(writer, "names", notice.Names);
        }

        WriteText(writer, "title", notice.Title);
        WriteNumber(writer, "old_chat_id", notice.OldChatId?.Value);
        WriteNumber(writer, "new_chat_id", notice.NewChatId?.Value);
        writer.WriteEndObject();
    }

    private static void WriteStrings(Utf8JsonWriter writer, string name, IReadOnlyList<string> values)
    {
        writer.WriteStartArray(name);
        foreach (string value in values)
        {
            writer.WriteStringValue(value);
        }

        writer.WriteEndArray();
    }

    private static void WriteText(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is not null)
        {
            writer.WriteString(name, value);
        }
    }

    private static void WriteNumber(Utf8JsonWriter writer, string name, long? value)
    {
        if (value is { } number)
        {
            writer.WriteNumber(name, number);
        }
    }

    private static string Seconds(DateTimeOffset instant) =>
        instant.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
}
