using ChatArchiverBot.Application.Archiving;
using ChatArchiverBot.Application.Tests.Fakes;
using ChatArchiverBot.Domain.Archive;
using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Application.Tests.Archiving;

public class AttachmentPlaceTests
{
    private static readonly ChatId Supergroup = new(-1009);

    [Fact]
    public async Task Entry_with_a_file_is_queued_with_the_place_of_the_file()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();

        await bench.RecordAsync(Bench.Document(Bench.Chat, 5, Bench.Start, "Акт.pdf"));

        Assert.Equal("Документи/2026-12/Акт (5).pdf", bench.Outbox.All.Last().Content!.File!.Path);
    }

    [Fact]
    public async Task Entry_without_a_file_is_queued_as_it_came()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();

        await bench.RecordAsync(Bench.Text(Bench.Chat, 5, Bench.Start));

        Assert.Null(bench.Outbox.All.Last().Content!.File);
    }

    [Fact]
    public async Task Place_follows_the_month_the_entry_is_filed_under()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();
        var newYear = new DateTimeOffset(2026, 12, 31, 22, 30, 0, TimeSpan.Zero);

        await bench.RecordAsync(Bench.Document(Bench.Chat, 5, newYear, "Акт.pdf"));

        Assert.Equal("Документи/2027-01/Акт (5).pdf", Assert.Single(bench.Outbox.File("Склад", "2027-01")).Content!.File!.Path);
    }

    [Fact]
    public async Task Message_numbers_that_start_again_after_a_migration_get_places_of_their_own()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();
        await bench.RecordAsync(Bench.Document(Bench.Chat, 5, Bench.Start, "Акт.pdf"));
        await bench.RecordAsync(new GroupEntry("Склад", ArchiveEntry.Migration(Bench.Chat, new MessageId(7), Bench.Start, Bench.Chat, Supergroup)));

        await bench.RecordAsync(Bench.Document(Supergroup, 5, Bench.Start.AddMinutes(1), "Акт.pdf"));
        await bench.RecordAsync(Bench.Document(Bench.Chat, 6, Bench.Start.AddMinutes(2), "Акт.pdf"));

        string?[] places = [.. bench.Outbox.All.Select(entry => entry.Content?.File?.Path).OfType<string>()];
        Assert.Equal(["Документи/2026-12/Акт (5).pdf", "Документи/2026-12/Акт (5-2).pdf", "Документи/2026-12/Акт (6).pdf"], places);
    }
}
