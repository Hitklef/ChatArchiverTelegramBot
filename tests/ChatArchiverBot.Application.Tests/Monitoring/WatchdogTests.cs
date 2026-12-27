using ChatArchiverBot.Application.Tests.Fakes;
using ChatArchiverBot.Domain.Monitoring;

namespace ChatArchiverBot.Application.Tests.Monitoring;

public class WatchdogTests
{
    [Fact]
    public async Task RunOnce_ReaderBehindLongerThanThreshold_OneAlertAndOneWhenItCatchesUp()
    {
        using var bench = new Bench();
        bench.Signals.NotifyAll(bench.Clock.Now);
        bench.Signals.Archive.MarkCaughtUp(bench.Signals.Archive.Version);
        bench.Signals.Attachments.MarkCaughtUp(bench.Signals.Attachments.Version);

        for (int minute = 0; minute < 7; minute++)
        {
            bench.Clock.Advance(TimeSpan.FromMinutes(1));
            await bench.Watchdog.RunOnceAsync(CancellationToken.None);
        }

        string alert = Assert.Single(bench.Notifier.Sent);
        Assert.Contains("База недоступна", alert, StringComparison.Ordinal);

        bench.Signals.Database.MarkCaughtUp(bench.Signals.Database.Version);
        await bench.Watchdog.RunOnceAsync(CancellationToken.None);

        Assert.Equal(2, bench.Notifier.Sent.Count);
        Assert.StartsWith("✅", bench.Notifier.Sent[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunOnce_FilesBehindLongerThanThreshold_AlertNamesTheFiles()
    {
        using var bench = new Bench();
        bench.Signals.Attachments.Notify(bench.Clock.Now);

        for (int minute = 0; minute < 7; minute++)
        {
            bench.Clock.Advance(TimeSpan.FromMinutes(1));
            await bench.Watchdog.RunOnceAsync(CancellationToken.None);
        }

        Assert.Contains("Передача вкладень в архів відстає", Assert.Single(bench.Notifier.Sent), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunOnce_ReaderCatchesUpWithinThreshold_NoAlert()
    {
        using var bench = new Bench();
        bench.Signals.NotifyAll(bench.Clock.Now);
        bench.Clock.Advance(TimeSpan.FromMinutes(2));
        await bench.Watchdog.RunOnceAsync(CancellationToken.None);

        foreach (var signal in bench.Signals.All)
        {
            signal.MarkCaughtUp(signal.Version);
        }

        bench.Clock.Advance(TimeSpan.FromMinutes(10));
        await bench.Watchdog.RunOnceAsync(CancellationToken.None);

        Assert.Empty(bench.Notifier.Sent);
        Assert.Empty(bench.BoardStore.Saved);
    }

    [Fact]
    public void MarkCaughtUp_NewDataArrivedDuringThePass_StaysPending()
    {
        using var bench = new Bench();
        var signal = bench.Signals.Archive;
        signal.Notify(bench.Clock.Now);
        long seen = signal.Version;
        signal.Notify(bench.Clock.Now.AddSeconds(1));

        signal.MarkCaughtUp(seen);

        Assert.Equal(bench.Clock.Now, signal.PendingSince);
        Assert.Equal(IncidentKind.ArchiveLagging, signal.LagKind);
    }
}
