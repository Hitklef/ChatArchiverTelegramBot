using ChatArchiverBot.Domain.Archive;
using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Infrastructure.Tests.Support;

/// <summary>Entries the tests are written with.</summary>
internal static class Sample
{
    public static readonly TimeZoneInfo Kyiv = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");
    public static readonly ChatId Chat = new(-1001234);
    public static readonly FolderName Folder = FolderName.From("ЖК Соняшник", 140);
    public static readonly ArchiveMonth December = new(2026, 12);
    public static readonly Sender Ivan = new(new UserId(11), "Іван Петренко", "ivan_p");
    public static readonly Sender Olena = new(new UserId(12), "Олена Коваль", null);
    public static readonly Sender Serhii = new(new UserId(13), "Сергій Мельник", null);

    public static DateTimeOffset At(int day, int hour, int minute, int month = 12)
    {
        var local = new DateTime(2026, month, day, hour, minute, 0, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, Kyiv.GetUtcOffset(local));
    }

    public static AttachedFile File(string? name = null, long? size = null) => new(name, null, size, "unique", "file-id");

    public static ArchiveEntry Text(long id, DateTimeOffset at, Sender from, string text) =>
        ArchiveEntry.Message(Chat, new MessageId(id), at, from, MessageContent.OfText(text, []));

    public static ArchiveEntry Of(long id, DateTimeOffset at, Sender from, MessageContent content) =>
        ArchiveEntry.Message(Chat, new MessageId(id), at, from, content);

    /// <summary>A document of the sample chat with the place the bot gives it, and <paramref name="fileId"/> to fetch it by.</summary>
    public static ArchiveEntry Document(long id, string name, long? size, string fileId = "file-id")
    {
        var file = new AttachedFile(name, null, size, "unique", fileId);
        ArchiveEntry entry = Of(id, At(14, 10, 0), Ivan, MessageContent.OfAttachment(MessageKind.Document, file, null, []));
        return entry.StoredAt(AttachmentPath.For(entry, December, 1, Kyiv)!);
    }

    public static ArchiveEntry Photo(long id, DateTimeOffset at, Sender from, string? album = null, string? caption = null) =>
        Of(id, at, from, MessageContent.OfAttachment(MessageKind.Photo, File(), caption, []).InAlbum(album));
}
