using System.Buffers;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using ChatArchiverBot.Domain.Archive;

namespace ChatArchiverBot.Infrastructure.Files;

/// <summary>
/// One line of <c>attachments/month.jsonl</c>: what became of the file of one entry. A line that
/// says <c>saved</c> is written only after the whole file is in the archive, so it is what tells
/// a complete file from one still being written.
/// </summary>
public static class AttachmentOutcomeLine
{
    private const int FormatVersion = 1;
    private const byte LineEnd = (byte)'\n';

    private static readonly JsonWriterOptions Options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static byte[] Write(ArchiveEntry entry, string path, string status, long? size, string? reason, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, Options))
        {
            writer.WriteStartObject();
            writer.WriteNumber("v", FormatVersion);

            // The key of the entry the file belongs to: a line met twice says the same thing twice.
            writer.WriteString("key", entry.Key.Value);
            writer.WriteNumber("chat_id", entry.ChatId.Value);
            WriteNumber(writer, "msg_id", entry.MessageId?.Value);
            writer.WriteString("path", path);
            writer.WriteString("status", status);
            WriteNumber(writer, "size", size);
            WriteText(writer, "reason", reason);
            writer.WriteString("at", at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
            writer.WriteEndObject();
        }

        buffer.Write([LineEnd]);
        return buffer.WrittenSpan.ToArray();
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
}
