using System.Buffers;
using System.Collections.Frozen;
using System.Globalization;
using System.Text;

namespace ChatArchiverBot.Domain.Archive;

/// <summary>
/// Where the file of a message lies in the folder of its chat: <c>kind/month/name (mark).extension</c>.
/// Worked out from the message alone, with nothing remembered and nothing looked up, so the same
/// message always gives the same path and two different files never share one.
/// </summary>
public static class AttachmentPath
{
    private const int StemLimit = 80;

    /// <summary>A name is at most 255 bytes on the disks of the archive: this leaves room for the mark and the extension whatever the script.</summary>
    private const int StemBytes = 160;
    private const int ExtensionLimit = 10;
    private const char Substitute = '_';
    private const string ForbiddenInNames = "<>:\"/\\|?*";

    private static readonly SearchValues<char> Alphanumeric =
        SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789");

    /// <summary>A sticker has no folder: it is not fetched.</summary>
    private static readonly FrozenDictionary<MessageKind, string> Folders = new Dictionary<MessageKind, string>
    {
        [MessageKind.Photo] = "Фото",
        [MessageKind.Document] = "Документи",
        [MessageKind.Video] = "Відео",
        [MessageKind.Audio] = "Аудіо",
        [MessageKind.Voice] = "Голосові",
        [MessageKind.VideoNote] = "Відеоповідомлення",
        [MessageKind.Animation] = "Анімації",
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<string, string> ExtensionsByMime = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = ".jpg",
        ["image/png"] = ".png",
        ["image/gif"] = ".gif",
        ["image/webp"] = ".webp",
        ["video/mp4"] = ".mp4",
        ["video/quicktime"] = ".mov",
        ["video/webm"] = ".webm",
        ["audio/mpeg"] = ".mp3",
        ["audio/ogg"] = ".ogg",
        ["audio/mp4"] = ".m4a",
        ["audio/x-wav"] = ".wav",
        ["application/pdf"] = ".pdf",
        ["application/zip"] = ".zip",
        ["text/plain"] = ".txt",
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenDictionary<MessageKind, string> ExtensionsByKind = new Dictionary<MessageKind, string>
    {
        [MessageKind.Photo] = ".jpg",
        [MessageKind.Video] = ".mp4",
        [MessageKind.Animation] = ".mp4",
        [MessageKind.VideoNote] = ".mp4",
        [MessageKind.Voice] = ".ogg",
        [MessageKind.Audio] = ".mp3",
    }.ToFrozenDictionary();

    /// <summary>
    /// Null when the entry carries no file that is fetched. <paramref name="numbering"/> is 1 for the
    /// first chat number of the folder and grows with each migration: message numbers start again then.
    /// </summary>
    public static string? For(ArchiveEntry entry, ArchiveMonth month, int numbering, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.MessageId is not { } message || entry.Content is not { File: { } file } content)
        {
            return null;
        }

        return Folders.TryGetValue(content.Kind, out string? folder)
            ? $"{folder}/{month}/{NameOf(entry, file, zone)} ({MarkOf(entry, message, file, numbering)}){ExtensionOf(content.Kind, file)}"
            : null;
    }

    private static string NameOf(ArchiveEntry entry, AttachedFile file, TimeZoneInfo zone)
    {
        string given = Stem(LastPart(file.OriginalName));
        return given.Length > 0
            ? given
            : TimeZoneInfo.ConvertTime(entry.Date, zone).ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);
    }

    /// <summary>What tells this file from every other one of the chat that has the same name.</summary>
    private static string MarkOf(ArchiveEntry entry, MessageId message, AttachedFile file, int numbering)
    {
        string number = numbering > 1
            ? string.Create(CultureInfo.InvariantCulture, $"{message.Value}-{numbering}")
            : message.Value.ToString(CultureInfo.InvariantCulture);

        // An edit may bring another file under the number of the message: the file itself is named, so the first one stays.
        return entry.Event == EntryEvent.Edit ? $"{number} ред {Cleaned(file.UniqueId)}" : number;
    }

    private static string ExtensionOf(MessageKind kind, AttachedFile file)
    {
        string name = LastPart(file.OriginalName);
        int dot = ExtensionStart(name);
        if (dot >= 0)
        {
            return name[dot..];
        }

        return file.MimeType is { } mime && ExtensionsByMime.TryGetValue(mime, out string? known)
            ? known
            : ExtensionsByKind.GetValueOrDefault(kind, ".bin");
    }

    /// <summary>The name without anything a sender could use to point outside the folder.</summary>
    private static string LastPart(string? name)
    {
        string given = name ?? string.Empty;
        return given[(given.LastIndexOfAny(['/', '\\']) + 1)..];
    }

    /// <summary>The position of the dot of a usable extension, or -1: a few Latin letters and digits after the last dot.</summary>
    private static int ExtensionStart(string name)
    {
        int dot = name.LastIndexOf('.');
        int length = name.Length - dot - 1;
        bool usable = dot > 0 && length is > 0 and <= ExtensionLimit && name.AsSpan(dot + 1).IndexOfAnyExcept(Alphanumeric) < 0;
        return usable ? dot : -1;
    }

    private static string Stem(string name)
    {
        int dot = ExtensionStart(name);
        string cleaned = Cleaned(dot >= 0 ? name[..dot] : name).Trim(' ', '.');
        return Shortened(cleaned).Trim(' ', '.');
    }

    /// <summary>Whole characters only: a pair of code units stays together or goes together.</summary>
    private static string Shortened(string text)
    {
        int length = 0;
        int bytes = 0;
        foreach (Rune rune in text.EnumerateRunes())
        {
            bytes += rune.Utf8SequenceLength;
            if (length + rune.Utf16SequenceLength > StemLimit || bytes > StemBytes)
            {
                break;
            }

            length += rune.Utf16SequenceLength;
        }

        return text[..length];
    }

    private static string Cleaned(string text) => string.Create(text.Length, text, (target, source) =>
    {
        for (int index = 0; index < source.Length; index++)
        {
            target[index] = IsAllowed(source[index]) ? source[index] : Substitute;
        }
    });

    private static bool IsAllowed(char letter) => !char.IsControl(letter) && !ForbiddenInNames.Contains(letter, StringComparison.Ordinal);
}
