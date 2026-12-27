using System.Text;
using ChatArchiverBot.Domain.Archive;
using ChatArchiverBot.Domain.Chats;
using ChatArchiverBot.Infrastructure.Files;
using ChatArchiverBot.Infrastructure.Tests.Support;

namespace ChatArchiverBot.Infrastructure.Tests.Files;

public class EntryLineTests
{
    private static readonly DateTimeOffset SavedAt = Sample.At(14, 12, 0);

    public static TheoryData<string> Kinds => [.. Entries.Keys];

    private static Dictionary<string, ArchiveEntry> Entries => new()
    {
        ["text"] = Sample.Text(1, Sample.At(14, 9, 14), Sample.Ivan, "Бетон привезли").InThread(12),
        ["links"] = Sample.Of(2, Sample.At(14, 9, 15), Sample.Ivan, MessageContent.OfText("тут", [new TextLink(0, 3, "https://example.com")])),
        ["reply"] = Sample.Of(
            3,
            Sample.At(14, 9, 20),
            Sample.Olena,
            MessageContent.OfText("так", []).InReplyTo(new ReplyReference(new MessageId(1), Sample.At(14, 9, 14), "Іван Петренко", "Бетон"))),
        ["forward"] = Sample.Of(4, Sample.At(14, 9, 21), Sample.Olena, MessageContent.OfText("так", []).ForwardedFrom(new ForwardOrigin("Петро"))),
        ["album"] = Sample.Photo(5, Sample.At(14, 9, 31), Sample.Ivan, "g1", "Накладні"),
        ["document"] = Sample.Of(
            6, Sample.At(14, 9, 45), Sample.Serhii, MessageContent.OfAttachment(MessageKind.Document, Sample.File("Кошторис.xlsx", 188416), null, [])),
        ["placed document"] = Sample.Document(17, "Кошторис.xlsx", 188416),
        ["sticker"] = Sample.Of(7, Sample.At(14, 9, 52), Sample.Serhii, MessageContent.OfSticker("😀", Sample.File())),
        ["location"] = Sample.Of(8, Sample.At(14, 9, 53), Sample.Serhii, MessageContent.OfLocation(new GeoPoint(50.4501, 30.5234))),
        ["contact"] = Sample.Of(9, Sample.At(14, 9, 54), Sample.Serhii, MessageContent.OfContact(new ContactCard("Марія", "+380501234567"))),
        ["poll"] = Sample.Of(10, Sample.At(14, 9, 55), Sample.Serhii, MessageContent.OfPoll(new PollSummary("Коли?", ["Сьогодні", "Завтра"]))),
        ["other"] = Sample.Of(11, Sample.At(14, 9, 56), Sample.Serhii, MessageContent.OfOther("dice")),
        ["edit"] = ArchiveEntry.Edit(
            Sample.Chat, new MessageId(1), Sample.At(14, 9, 14), Sample.At(14, 10, 2), Sample.Ivan, MessageContent.OfText("Бетон", [])),
        ["joined"] = ArchiveEntry.ServiceMessage(
            Sample.Chat, new MessageId(12), Sample.At(14, 10, 15), Sample.Ivan, ServiceNotice.MembersJoined(["Марія", "Петро"])),
        ["left"] = ArchiveEntry.ServiceMessage(Sample.Chat, new MessageId(13), Sample.At(14, 10, 16), null, ServiceNotice.MemberLeft("Марія")),
        ["pinned"] = ArchiveEntry.ServiceMessage(Sample.Chat, new MessageId(14), Sample.At(14, 10, 17), Sample.Ivan, ServiceNotice.Pinned()),
        ["title"] = ArchiveEntry.ServiceMessage(Sample.Chat, new MessageId(15), Sample.At(14, 10, 18), Sample.Ivan, ServiceNotice.NewTitle("Нова")),
        ["migrated"] = ArchiveEntry.Migration(Sample.Chat, new MessageId(16), Sample.At(14, 10, 19), new ChatId(-5), Sample.Chat),
        ["bot added"] = ArchiveEntry.BotStatus(Sample.Chat, Sample.At(14, 10, 20), ServiceNotice.BotAdded()),
        ["bot removed"] = ArchiveEntry.BotStatus(Sample.Chat, Sample.At(14, 10, 21), ServiceNotice.BotRemoved()),
    };

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Line_of_every_kind_is_read_back_without_loss(string kind)
    {
        ArchiveEntry entry = Entries[kind];
        byte[] line = EntryLineWriter.Write(entry, SavedAt);

        StoredEntry? read = EntryLineReader.TryRead(line.AsMemory(0, line.Length - 1));

        Assert.NotNull(read);
        Assert.Equal(entry.Key, read.Entry.Key);
        Assert.Equal(SavedAt, read.SavedAt);
        Assert.Equal(Encoding.UTF8.GetString(line), Encoding.UTF8.GetString(EntryLineWriter.Write(read.Entry, read.SavedAt)));
    }

    [Fact]
    public void Line_of_a_file_that_is_fetched_names_its_place()
    {
        using var line = System.Text.Json.JsonDocument.Parse(EntryLineWriter.Write(Entries["placed document"], SavedAt));
        using var plain = System.Text.Json.JsonDocument.Parse(EntryLineWriter.Write(Entries["document"], SavedAt));

        Assert.Equal("Документи/2026-12/Кошторис (17).xlsx", line.RootElement.GetProperty("file").GetProperty("path").GetString());
        Assert.False(plain.RootElement.GetProperty("file").TryGetProperty("path", out _));
    }

    [Fact]
    public void Place_of_the_file_is_read_back()
    {
        byte[] line = EntryLineWriter.Write(Entries["placed document"], SavedAt);

        StoredEntry? read = EntryLineReader.TryRead(line.AsMemory(0, line.Length - 1));

        Assert.Equal("Документи/2026-12/Кошторис (17).xlsx", read!.Entry.Content!.File!.Path);
    }

    [Fact]
    public void Line_carries_the_key_that_tells_a_repeat()
    {
        using var line = System.Text.Json.JsonDocument.Parse(EntryLineWriter.Write(Entries["text"], SavedAt));

        Assert.Equal(Entries["text"].Key.Value, line.RootElement.GetProperty("key").GetString());
    }

    [Fact]
    public void Line_is_one_line_with_cyrillic_as_it_is()
    {
        string line = Encoding.UTF8.GetString(EntryLineWriter.Write(Entries["text"], SavedAt));

        Assert.Contains("Бетон привезли", line, StringComparison.Ordinal);
        Assert.EndsWith("\n", line, StringComparison.Ordinal);
        Assert.Equal(1, line.Count(character => character == '\n'));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{\"v\":1,\"event\":\"message\",\"chat_id\":-1,\"msg")]
    [InlineData("{\"v\":1,\"event\":\"message\"}")]
    [InlineData("{\"v\":1,\"event\":\"unknown\",\"chat_id\":-1,\"date\":\"2026-12-14T07:14:00Z\",\"saved_at\":\"2026-12-14T07:14:00Z\"}")]
    public void Damaged_line_is_not_an_entry(string line)
    {
        Assert.Null(EntryLineReader.TryRead(Encoding.UTF8.GetBytes(line)));
    }

    [Fact]
    public void Every_kind_has_a_name_of_its_own_in_the_file()
    {
        string[] kinds = [.. Enum.GetValues<MessageKind>().Select(EntryNames.Of)];
        string[] notices = [.. Enum.GetValues<ServiceKind>().Select(EntryNames.Of)];

        Assert.Equal(kinds.Length, kinds.Distinct().Count());
        Assert.Equal(notices.Length, notices.Distinct().Count());
    }
}
