using ChatArchiverBot.Application.Archiving;
using ChatArchiverBot.Application.Tests.Fakes;
using ChatArchiverBot.Domain.Archive;
using ChatArchiverBot.Domain.Chats;
using ChatArchiverBot.Domain.Monitoring;

namespace ChatArchiverBot.Application.Tests.Archiving;

public class RecordUpdatesTests
{
    [Fact]
    public async Task Execute_MessageOfRegisteredChat_IsWrittenFlushedAndWakesReaders()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();

        await bench.RecordAsync(Bench.Text(Bench.Chat, 1, Bench.Start));

        Assert.Equal(2, bench.Outbox.File("Склад", "2026-12").Count);
        Assert.Equal(2, bench.Outbox.Flushes);
        Assert.NotNull(bench.Signals.Archive.PendingSince);
        Assert.NotNull(bench.Signals.Database.PendingSince);
    }

    [Fact]
    public async Task Execute_SameBatchTwice_QueuesItAgainUnderTheSameKeys()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();
        IncomingUpdate[] batch = [Bench.Text(Bench.Chat, 1, Bench.Start), Bench.Text(Bench.Chat, 2, Bench.Start)];

        await bench.RecordAsync(batch);
        await bench.RecordAsync(batch);

        // The bot does not look for repeats: the key is what lets the reader of the archive drop them.
        Assert.Equal(5, bench.Outbox.All.Count());
        Assert.Equal(3, bench.Outbox.All.Select(entry => entry.Key).Distinct().Count());
    }

    [Fact]
    public async Task Execute_UnknownGroup_SavesNothingAndAlertsAtOnce()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();

        await bench.RecordAsync(new GroupEntry("Чужа група", Bench.Text(new ChatId(-77), 1, Bench.Start, "секрет").Entry));

        Assert.Single(bench.Outbox.All);
        string alert = Assert.Single(bench.Notifier.Sent);
        Assert.Contains("Чужа група", alert, StringComparison.Ordinal);
        Assert.Contains("-77", alert, StringComparison.Ordinal);
        Assert.DoesNotContain("секрет", alert, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Execute_InactiveChat_SavesNothingAndDoesNotAlert()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();
        await bench.RecordAsync(Bench.Removed(Bench.Chat, Bench.Start.AddMinutes(1)));
        int before = bench.Outbox.All.Count();

        await bench.RecordAsync(Bench.Text(Bench.Chat, 5, Bench.Start.AddMinutes(2)));

        Assert.Equal(before, bench.Outbox.All.Count());
        Assert.Empty(bench.Notifier.Sent);
    }

    [Fact]
    public async Task Execute_MessagesAroundKyivMidnightOfMonthEnd_GoToDifferentFiles()
    {
        using var bench = new Bench();
        bench.Clock.Now = new DateTimeOffset(2026, 11, 30, 20, 0, 0, TimeSpan.Zero);
        await bench.Starter.ExecuteAsync(CancellationToken.None);
        await bench.RecordAsync(Bench.Added(Bench.Chat, "Склад", Bench.Admin, bench.Clock.Now));
        bench.Clock.Now = new DateTimeOffset(2026, 11, 30, 22, 5, 0, TimeSpan.Zero);

        await bench.RecordAsync(
            Bench.Text(Bench.Chat, 1, new DateTimeOffset(2026, 11, 30, 21, 59, 0, TimeSpan.Zero)),
            Bench.Text(Bench.Chat, 2, new DateTimeOffset(2026, 11, 30, 22, 1, 0, TimeSpan.Zero)));

        Assert.Equal(2, bench.Outbox.File("Склад", "2026-11").Count);
        Assert.Single(bench.Outbox.File("Склад", "2026-12"));
    }

    [Fact]
    public async Task Execute_LateEvent_GoesToTheMonthItHappenedIn()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();

        await bench.RecordAsync(Bench.Text(Bench.Chat, 1, new DateTimeOffset(2026, 11, 20, 9, 0, 0, TimeSpan.Zero)));

        Assert.Single(bench.Outbox.File("Склад", "2026-11"));
        Assert.Single(bench.Outbox.File("Склад", "2026-12"));
    }

    [Fact]
    public async Task Execute_WriteFails_ThrowsAndTheRetryStillWritesTheLine()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();
        bench.Outbox.FailingAppends = 1;
        IncomingUpdate[] batch = [Bench.Text(Bench.Chat, 1, Bench.Start), Bench.Text(Bench.Chat, 2, Bench.Start)];

        await Assert.ThrowsAsync<IOException>(() => bench.RecordAsync(batch));
        await bench.RecordAsync(batch);

        Assert.Equal([1L, 2L], MessageIds(bench));
        Assert.Equal(1, bench.Outbox.Discards);
    }

    [Fact]
    public async Task Execute_HandlerFails_LinesStayWrittenAndFailureBecomesIncident()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();
        bench.Reaction.Fails = true;

        await bench.RecordAsync(Bench.Text(Bench.Chat, 1, Bench.Start), Bench.Removed(Bench.Chat, Bench.Start.AddMinutes(1)));

        Assert.Equal([1L], MessageIds(bench));
        Assert.Contains(bench.BoardStore.Saved, incident => incident.Key.Kind == IncidentKind.EventHandlerFailing);
    }

    private static IEnumerable<long> MessageIds(Bench bench) =>
        bench.Outbox.All.Where(entry => entry.MessageId is not null).Select(entry => entry.MessageId!.Value.Value);
}
