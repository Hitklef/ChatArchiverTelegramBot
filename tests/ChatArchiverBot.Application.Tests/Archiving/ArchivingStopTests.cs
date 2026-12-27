using ChatArchiverBot.Application.Archiving;
using ChatArchiverBot.Application.Tests.Fakes;
using ChatArchiverBot.Domain.Archive;
using ChatArchiverBot.Domain.Chats;
using Microsoft.Extensions.Logging;

namespace ChatArchiverBot.Application.Tests.Archiving;

public sealed class ArchivingStopTests
{
    private static readonly DateTimeOffset Removal = Bench.Start.AddMinutes(5);

    [Fact]
    public async Task Removed_by_the_one_who_added_it_is_logged_and_written_but_nobody_is_told()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();

        await bench.RecordAsync(Bench.Removed(Bench.Chat, Removal));

        Assert.Empty(bench.Notifier.Sent);
        Assert.Equal(ServiceKind.BotRemoved, bench.Outbox.All.Last().Service!.Kind);
        var record = Assert.Single(bench.StopLog.Records);
        Assert.Equal((LogLevel.Information, "ArchivingStopped"), (record.Level, record.Event));
        Assert.Equal(
            (Bench.Chat.Value, "Склад", StopReason.RemovedByAdder, Bench.Admin.Value, "Адмін", Removal),
            ((long)record.Fields["ChatId"]!, (string)record.Fields["Folder"]!, (StopReason)record.Fields["Reason"]!,
                (long)record.Fields["UserId"]!, (string)record.Fields["UserName"]!, (DateTimeOffset)record.Fields["At"]!));
    }

    [Fact]
    public async Task Removed_by_anybody_else_tells_the_administrators_who_when_and_from_which_chat()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();

        await bench.RecordAsync(Bench.RemovedBy(Bench.Chat, Bench.Stranger, "Іван Петренко", Removal));

        Assert.Equal(
            "🛑 Запис чату зупинено: «Склад» (-10)\n"
            + "Коли: 14.12.2026 09:05\n"
            + "Причина: бота вилучив користувач Іван Петренко (id 99).\n"
            + "Архів збережено. Запис відновиться, коли бота знову додасть адміністратор.",
            Assert.Single(bench.Notifier.Sent));
        Assert.Equal(StopReason.RemovedByUser, Assert.Single(bench.StopLog.Records).Fields["Reason"]);
        Assert.False(bench.RegistryStore.Saved[0].IsActive);
        Assert.Equal(ServiceKind.BotRemoved, bench.Outbox.All.Last().Service!.Kind);
    }

    [Fact]
    public async Task Removed_by_an_anonymous_administrator_says_that_nobody_is_named()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();

        await bench.RecordAsync(Bench.RemovedBy(Bench.Chat, null, null, Removal));

        Assert.Contains("Telegram не назвав, хто це зробив", Assert.Single(bench.Notifier.Sent), StringComparison.Ordinal);
        var record = Assert.Single(bench.StopLog.Records);
        Assert.Equal((StopReason.RemovedByUnknown, null), (record.Fields["Reason"], record.Fields["UserId"]));
    }

    [Fact]
    public async Task Redelivered_removal_tells_once_and_its_second_line_has_the_same_key()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();
        BotMembershipChange removal = Bench.RemovedBy(Bench.Chat, Bench.Stranger, "Іван", Removal);

        await bench.RecordAsync(removal);
        await bench.RecordAsync(removal);

        Assert.Single(bench.Notifier.Sent);
        Assert.Equal(2, bench.Outbox.All.Select(entry => entry.Key).Distinct().Count());
    }

    [Theory]
    [InlineData(StopReason.ChatDeleted, "Причина: чат видалено.")]
    [InlineData(StopReason.MembershipLost, "Причина: бот більше не учасник чату; повідомлення про вилучення не надходило.")]
    public async Task Chat_found_gone_is_stopped_written_and_told_with_its_reason(StopReason reason, string words)
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();

        await bench.RecordAsync(new ChatLost(Bench.Chat, reason, Removal));

        Assert.False(bench.RegistryStore.Saved[0].IsActive);
        Assert.Equal(ServiceKind.BotRemoved, bench.Outbox.All.Last().Service!.Kind);
        Assert.Contains(words, Assert.Single(bench.Notifier.Sent), StringComparison.Ordinal);
        Assert.Equal(reason, Assert.Single(bench.StopLog.Records).Fields["Reason"]);
    }

    [Fact]
    public async Task Chat_found_gone_after_its_removal_in_the_same_batch_is_not_stopped_twice()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();

        await bench.RecordAsync(
            Bench.RemovedBy(Bench.Chat, Bench.Stranger, "Іван", Removal), new ChatLost(Bench.Chat, StopReason.ChatDeleted, Removal.AddMinutes(1)));

        Assert.Single(bench.Notifier.Sent);
        Assert.Equal(2, bench.Outbox.All.Count());
    }

    [Fact]
    public async Task Messages_before_the_removal_in_one_batch_are_kept_and_those_after_it_are_not()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();

        await bench.RecordAsync(
            Bench.Text(Bench.Chat, 1, Removal.AddMinutes(-1)),
            Bench.RemovedBy(Bench.Chat, Bench.Stranger, "Іван", Removal),
            Bench.Text(Bench.Chat, 2, Removal.AddMinutes(1)));

        Assert.Equal(3, bench.Outbox.All.Count());
        Assert.Equal(ServiceKind.BotRemoved, bench.Outbox.All.Last().Service!.Kind);
    }

    [Fact]
    public async Task Notice_that_reached_nobody_is_a_warning_in_the_log()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();
        bench.Notifier.IsDown = true;

        await bench.RecordAsync(Bench.RemovedBy(Bench.Chat, Bench.Stranger, "Іван", Removal));

        Assert.Equal(
            [(LogLevel.Information, "ArchivingStopped"), (LogLevel.Warning, "StopNoticeNotDelivered")],
            bench.StopLog.Records.Select(record => (record.Level, record.Event)));
    }
}
