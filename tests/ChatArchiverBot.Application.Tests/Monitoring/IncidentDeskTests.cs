using ChatArchiverBot.Application.Tests.Fakes;
using ChatArchiverBot.Domain.Monitoring;

namespace ChatArchiverBot.Application.Tests.Monitoring;

public class IncidentDeskTests
{
    private static readonly IncidentKey Disk = new(IncidentKind.DiskWriteFailed);
    private static readonly IncidentKey Database = new(IncidentKind.DatabaseUnavailable);

    [Fact]
    public async Task Report_HundredSameFailures_OneMessageAndOneAtTheEndWithCounter()
    {
        using var bench = new Bench();
        for (int attempt = 0; attempt < 100; attempt++)
        {
            await bench.Desk.ReportAsync(Disk, "disk full", CancellationToken.None);
        }

        Assert.Single(bench.Notifier.Sent);
        bench.Clock.Advance(TimeSpan.FromMinutes(12));
        await bench.Desk.ClearAsync(Disk, CancellationToken.None);

        Assert.Equal(2, bench.Notifier.Sent.Count);
        Assert.Contains("Повторів: 100", bench.Notifier.Sent[1], StringComparison.Ordinal);
        Assert.Contains("12 хв", bench.Notifier.Sent[1], StringComparison.Ordinal);
        Assert.Empty(bench.BoardStore.Saved);
    }

    [Fact]
    public async Task Report_FailureThatPassesBeforeThreshold_IsNeverAnnounced()
    {
        using var bench = new Bench();
        await bench.Desk.ReportAsync(Database, "refused", CancellationToken.None);
        bench.Clock.Advance(TimeSpan.FromMinutes(2));

        await bench.Desk.ClearAsync(Database, CancellationToken.None);
        bench.Clock.Advance(TimeSpan.FromHours(1));
        await bench.Desk.AnnounceDueAsync(CancellationToken.None);

        Assert.Empty(bench.Notifier.Sent);
    }

    [Fact]
    public async Task AnnounceDue_AfterThreshold_SendsOnceThenRemindsBySchedule()
    {
        using var bench = new Bench();
        await bench.Desk.ReportAsync(Database, "refused", CancellationToken.None);

        bench.Clock.Advance(TimeSpan.FromMinutes(5));
        await bench.Desk.AnnounceDueAsync(CancellationToken.None);
        await bench.Desk.AnnounceDueAsync(CancellationToken.None);
        Assert.Single(bench.Notifier.Sent);

        bench.Clock.Advance(TimeSpan.FromHours(1));
        await bench.Desk.AnnounceDueAsync(CancellationToken.None);
        Assert.Equal(2, bench.Notifier.Sent.Count);
        Assert.StartsWith("⏰", bench.Notifier.Sent[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Report_TelegramDown_MessageGoesOutOnceItIsBack()
    {
        using var bench = new Bench();
        bench.Notifier.IsDown = true;
        await bench.Desk.ReportAsync(Disk, "disk full", CancellationToken.None);
        await bench.Desk.AnnounceDueAsync(CancellationToken.None);
        Assert.DoesNotContain(bench.Reaction.Seen, seen => seen is IncidentOpened);

        bench.Notifier.IsDown = false;
        await bench.Desk.AnnounceDueAsync(CancellationToken.None);

        Assert.Single(bench.Notifier.Sent);
        Assert.Single(bench.Reaction.Seen, seen => seen is IncidentOpened);
    }

    [Fact]
    public async Task Report_BoardCannotBeSaved_AlertStillGoesOut()
    {
        using var bench = new Bench();
        bench.BoardStore.FailsToSave = true;

        await bench.Desk.ReportAsync(Disk, "disk full", CancellationToken.None);
        await bench.Desk.ReportAsync(Disk, "disk full", CancellationToken.None);

        Assert.Single(bench.Notifier.Sent);
    }

    [Fact]
    public async Task Clear_NothingOngoing_DoesNotTouchTheStore()
    {
        using var bench = new Bench();

        await bench.Desk.ClearAsync(Disk, CancellationToken.None);
        await bench.Desk.AnnounceDueAsync(CancellationToken.None);

        Assert.Equal(0, bench.BoardStore.Saves);
    }

    [Fact]
    public async Task Report_ManyAtOnce_NoneIsLost()
    {
        using var bench = new Bench();

        await Task.WhenAll(Enumerable.Range(0, 50).Select(_ =>
            Task.Run(() => bench.Desk.ReportAsync(Disk, "disk full", CancellationToken.None))));

        // Two writes: the incident appeared, its alert went out. The counter alone is not worth one;
        // the reminder is, and it carries the counter with it.
        int savesForFiftyReports = bench.BoardStore.Saves;
        bench.Clock.Advance(TimeSpan.FromHours(1));
        await bench.Desk.AnnounceDueAsync(CancellationToken.None);

        Assert.Equal(2, savesForFiftyReports);
        Assert.Equal(50, Assert.Single(bench.BoardStore.Saved).Occurrences);
        Assert.Equal(2, bench.Notifier.Sent.Count);
    }

    [Fact]
    public async Task Restart_AnnouncedIncident_IsNotAnnouncedAgain()
    {
        using var bench = new Bench();
        await bench.Desk.ReportAsync(Disk, "disk full", CancellationToken.None);
        using var restarted = new ChatArchiverBot.Application.Monitoring.IncidentDesk(
            bench.BoardStore, bench.Notifier, bench.Dispatcher, Bench.Kyiv, bench.Clock,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ChatArchiverBot.Application.Monitoring.IncidentDesk>.Instance);

        await restarted.AnnounceDueAsync(CancellationToken.None);

        Assert.Single(bench.Notifier.Sent);
    }
}
