using ChatArchiverBot.Application.Archiving;
using ChatArchiverBot.Application.Chats;
using ChatArchiverBot.Application.Tests.Fakes;
using ChatArchiverBot.Domain.Archive;
using ChatArchiverBot.Domain.Chats;
using ChatArchiverBot.Domain.Monitoring;

namespace ChatArchiverBot.Application.Tests.Archiving;

public class ChatScenariosTests
{
    private static readonly ChatId Supergroup = new(-1001);

    [Fact]
    public async Task Added_ByAdministrator_RegistersAndWritesStartLine()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();

        Assert.Equal("Склад", Assert.Single(bench.RegistryStore.Saved).Folder.Value);
        Assert.Equal(ServiceKind.BotAdded, Assert.Single(bench.Outbox.All).Service!.Kind);
        Assert.Empty(bench.Gateway.Left);
    }

    [Fact]
    public async Task Added_ByStranger_SavesNothingAndLeaves()
    {
        using var bench = new Bench();
        await bench.Starter.ExecuteAsync(CancellationToken.None);

        await bench.RecordAsync(Bench.Added(Bench.Chat, "Чужий", Bench.Stranger));

        Assert.Empty(bench.RegistryStore.Saved);
        Assert.Empty(bench.Outbox.All);
        Assert.Equal([Bench.Chat], bench.Gateway.Left);
    }

    [Fact]
    public async Task Added_Anonymously_SavesNothingAndLeaves()
    {
        using var bench = new Bench();
        await bench.Starter.ExecuteAsync(CancellationToken.None);

        await bench.RecordAsync(Bench.Added(Bench.Chat, "Анонім", null));

        Assert.Empty(bench.RegistryStore.Saved);
        Assert.Equal([Bench.Chat], bench.Gateway.Left);
    }

    [Fact]
    public async Task Added_Redelivered_RegistersOnceAndRepeatsTheStartLineUnderItsKey()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();

        await bench.RecordAsync(Bench.Added(Bench.Chat, "Склад", Bench.Admin));

        Assert.Single(bench.RegistryStore.Saved);
        Assert.Single(bench.Outbox.All.Select(entry => entry.Key).Distinct());
    }

    [Fact]
    public async Task Added_CrashAfterRegistryWasSaved_RetryWritesTheMissingStartLine()
    {
        using var bench = new Bench();
        await bench.Starter.ExecuteAsync(CancellationToken.None);
        bench.Outbox.FailingAppends = 1;
        await Assert.ThrowsAsync<IOException>(() => bench.RecordAsync(Bench.Added(Bench.Chat, "Склад", Bench.Admin)));
        Assert.Single(bench.RegistryStore.Saved);
        Assert.Empty(bench.Outbox.All);

        await bench.RecordAsync(Bench.Added(Bench.Chat, "Склад", Bench.Admin));

        Assert.Equal(ServiceKind.BotAdded, Assert.Single(bench.Outbox.All).Service!.Kind);
    }

    [Fact]
    public async Task RightsChanged_InRegisteredChat_ChangesNothing()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();

        await bench.RecordAsync(new BotMembershipChange(Bench.Chat, "Склад", Bench.Stranger, "Хтось", WasMember: true, IsMember: true, Bench.Start));
        await bench.RecordAsync(Bench.Text(Bench.Chat, 1, Bench.Start));

        Assert.Empty(bench.Gateway.Left);
        Assert.True(bench.RegistryStore.Saved[0].IsActive);
        Assert.Equal(2, bench.Outbox.All.Count());
    }

    [Fact]
    public async Task Removed_ChatBecomesInactive_ArchiveStaysAndGetsStopLine()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();

        await bench.RecordAsync(Bench.Removed(Bench.Chat, Bench.Start.AddMinutes(5)));
        await bench.RecordAsync(Bench.Removed(Bench.Chat, Bench.Start.AddMinutes(5)));

        Assert.False(bench.RegistryStore.Saved[0].IsActive);
        Assert.Equal(
            [ServiceKind.BotAdded, ServiceKind.BotRemoved, ServiceKind.BotRemoved], bench.Outbox.All.Select(entry => entry.Service!.Kind));
        Assert.Equal(2, bench.Outbox.All.Select(entry => entry.Key).Distinct().Count());
    }

    [Fact]
    public async Task ReAdded_AfterRemoval_UsesTheSameFolder()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();
        await bench.RecordAsync(Bench.Removed(Bench.Chat, Bench.Start.AddMinutes(5)));

        await bench.RecordAsync(Bench.Added(Bench.Chat, "Інша назва", Bench.Admin, Bench.Start.AddMinutes(9)));
        await bench.RecordAsync(Bench.Text(Bench.Chat, 1, Bench.Start.AddMinutes(10)));

        Assert.Equal("Склад", Assert.Single(bench.RegistryStore.Saved).Folder.Value);
        Assert.Equal(4, bench.Outbox.File("Склад", "2026-12").Count);
    }

    [Fact]
    public async Task Renamed_FolderStaysAndServiceLineIsWritten()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();
        ArchiveEntry renamed = ArchiveEntry.ServiceMessage(
            Bench.Chat, new MessageId(3), Bench.Start, null, ServiceNotice.NewTitle("Склад 2"));

        await bench.RecordAsync(new GroupEntry("Склад 2", renamed));

        Assert.Equal("Склад", bench.RegistryStore.Saved[0].Folder.Value);
        Assert.Equal("Склад 2", bench.RegistryStore.Saved[0].Title);
        Assert.Equal(ServiceKind.NewTitle, bench.Outbox.All.Last().Service!.Kind);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Migrated_InEitherOrder_BothLinesShareOneKeyAndArchivingContinuesInTheSameFolder(bool oldChatFirst)
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();
        var fromOld = new GroupEntry("Склад", ArchiveEntry.Migration(Bench.Chat, new MessageId(7), Bench.Start, Bench.Chat, Supergroup));
        var fromNew = new GroupEntry("Склад", ArchiveEntry.Migration(Supergroup, new MessageId(1), Bench.Start, Bench.Chat, Supergroup));

        await bench.RecordAsync(oldChatFirst ? [fromOld, fromNew] : [fromNew, fromOld]);
        await bench.RecordAsync(Bench.Text(Supergroup, 2, Bench.Start.AddMinutes(1)));

        ArchivedChatState chat = Assert.Single(bench.RegistryStore.Saved);
        Assert.Equal(Supergroup, chat.ChatId);
        Assert.Equal("Склад", chat.Folder.Value);
        Assert.Single(bench.Outbox.All.Where(entry => entry.Service?.Kind == ServiceKind.Migrated).Select(entry => entry.Key).Distinct());
        Assert.Equal(4, bench.Outbox.File("Склад", "2026-12").Count);
    }

    [Fact]
    public async Task Migrated_CrashAfterRegistryWasSaved_RetryStillWritesTheServiceLine()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();
        var fromOld = new GroupEntry("Склад", ArchiveEntry.Migration(Bench.Chat, new MessageId(7), Bench.Start, Bench.Chat, Supergroup));
        bench.Outbox.FailingAppends = 1;
        await Assert.ThrowsAsync<IOException>(() => bench.RecordAsync(fromOld));
        Assert.Equal(Supergroup, bench.RegistryStore.Saved[0].ChatId);

        await bench.RecordAsync(fromOld);

        Assert.Single(bench.Outbox.All, entry => entry.Service?.Kind == ServiceKind.Migrated);
    }

    [Fact]
    public async Task Start_CorruptedRegistry_ReportsAtOnceAndRefusesToStart()
    {
        using var bench = new Bench();
        bench.RegistryStore.IsCorrupted = true;

        bool started = await bench.Starter.ExecuteAsync(CancellationToken.None);

        Assert.False(started);
        Assert.Contains("Реєстр чатів зіпсований", Assert.Single(bench.Notifier.Sent), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Start_RegistryNotKnown_ReportsAndIsWorthTryingAgain()
    {
        using var bench = new Bench();
        bench.RegistryStore.IsUnavailable = true;

        await Assert.ThrowsAsync<RegistryUnavailableException>(() => bench.Starter.ExecuteAsync(CancellationToken.None));
        bench.RegistryStore.IsUnavailable = false;
        bool started = await bench.Starter.ExecuteAsync(CancellationToken.None);

        Assert.True(started);
        Assert.Contains("Файл реєстру чатів зник", bench.Notifier.Sent[0], StringComparison.Ordinal);
        Assert.DoesNotContain(bench.BoardStore.Saved, incident => incident.Key.Kind == IncidentKind.RegistryUnavailable);
    }

    [Fact]
    public async Task Start_ExistingChats_RegistryIsLoadedAndSaved()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();
        int saves = bench.RegistryStore.Saves;

        Assert.True(await bench.Starter.ExecuteAsync(CancellationToken.None));

        Assert.Equal(saves + 1, bench.RegistryStore.Saves);
    }
}
