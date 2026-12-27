using ChatArchiverBot.Application.Archiving;
using ChatArchiverBot.Application.Chats;
using ChatArchiverBot.Application.Tests.Fakes;
using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Application.Tests.Chats;

public sealed class ChatPresenceCheckTests
{
    private static readonly TimeSpan Period = TimeSpan.FromMinutes(30);

    [Fact]
    public async Task One_bad_answer_stops_nothing_and_the_same_answer_again_reports_the_chat_once()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();
        bench.Gateway.Presence[Bench.Chat] = ChatPresence.Deleted;

        Assert.Empty(await LookAsync(bench));
        DateTimeOffset second = bench.Clock.GetUtcNow();
        var lost = Assert.IsType<ChatLost>(Assert.Single(await LookAsync(bench)));

        Assert.Equal((Bench.Chat, StopReason.ChatDeleted, second), (lost.ChatId, lost.Reason, lost.At));
    }

    [Fact]
    public async Task Bot_that_is_no_longer_a_member_is_reported_as_a_lost_membership()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();
        bench.Gateway.Presence[Bench.Chat] = ChatPresence.NotMember;

        await LookAsync(bench);

        Assert.Equal(StopReason.MembershipLost, Assert.IsType<ChatLost>(Assert.Single(await LookAsync(bench))).Reason);
    }

    [Theory]
    [InlineData(ChatPresence.Present)]
    [InlineData(ChatPresence.Unknown)]
    [InlineData(ChatPresence.NotMember)]
    public async Task Any_other_answer_in_between_starts_the_count_again(ChatPresence between)
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();

        bench.Gateway.Presence[Bench.Chat] = ChatPresence.Deleted;
        Assert.Empty(await LookAsync(bench));
        bench.Gateway.Presence[Bench.Chat] = between;
        Assert.Empty(await LookAsync(bench));
        bench.Gateway.Presence[Bench.Chat] = ChatPresence.Deleted;
        Assert.Empty(await LookAsync(bench));

        Assert.Single(await LookAsync(bench));
    }

    [Fact]
    public async Task Chats_are_asked_about_once_per_period_and_stopped_chats_never()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();
        ChatId stopped = new(-20);
        await bench.RecordAsync(Bench.Added(stopped, "Офіс", Bench.Admin), Bench.Removed(stopped, Bench.Start.AddMinutes(1)));

        await bench.Presence.DueAsync(CancellationToken.None);
        bench.Clock.Advance(Period - TimeSpan.FromSeconds(1));
        await bench.Presence.DueAsync(CancellationToken.None);
        Assert.Equal([Bench.Chat], bench.Gateway.Asked);

        bench.Clock.Advance(TimeSpan.FromSeconds(1));
        await bench.Presence.DueAsync(CancellationToken.None);
        Assert.Equal([Bench.Chat, Bench.Chat], bench.Gateway.Asked);
    }

    [Fact]
    public async Task Chat_that_telegram_does_not_find_is_told_about_once_and_is_not_stopped()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();
        bench.Gateway.Presence[Bench.Chat] = ChatPresence.Unavailable;

        Assert.Empty(await LookAsync(bench));
        Assert.Empty(bench.Notifier.Sent);
        Assert.Empty(await LookAsync(bench));
        Assert.Empty(await LookAsync(bench));

        string notice = Assert.Single(bench.Notifier.Sent);
        Assert.StartsWith("⚠️ Чат недоступний: «Склад» (-10)\n", notice, StringComparison.Ordinal);
        Assert.Contains("Запис не зупинено", notice, StringComparison.Ordinal);
        Assert.True(bench.RegistryStore.Saved[0].IsActive);
    }

    [Fact]
    public async Task Chat_that_came_back_and_went_missing_again_is_told_about_again()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();
        bench.Gateway.Presence[Bench.Chat] = ChatPresence.Unavailable;
        await LookAsync(bench);
        await LookAsync(bench);

        bench.Gateway.Presence[Bench.Chat] = ChatPresence.Present;
        await LookAsync(bench);
        bench.Gateway.Presence[Bench.Chat] = ChatPresence.Unavailable;
        await LookAsync(bench);
        await LookAsync(bench);

        Assert.Equal(2, bench.Notifier.Sent.Count);
    }

    [Fact]
    public async Task Notice_about_a_missing_chat_that_reached_nobody_is_sent_at_the_next_look()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();
        bench.Gateway.Presence[Bench.Chat] = ChatPresence.Unavailable;
        bench.Notifier.IsDown = true;
        await LookAsync(bench);
        await LookAsync(bench);

        bench.Notifier.IsDown = false;
        await LookAsync(bench);

        Assert.Single(bench.Notifier.Sent);
    }

    [Fact]
    public async Task Suspicion_does_not_outlive_a_removal_and_a_new_addition_of_the_bot()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();
        bench.Gateway.Presence[Bench.Chat] = ChatPresence.NotMember;
        Assert.Empty(await LookAsync(bench));

        await bench.RecordAsync(
            Bench.Removed(Bench.Chat, Bench.Start.AddMinutes(1)), Bench.Added(Bench.Chat, "Склад", Bench.Admin, Bench.Start.AddMinutes(2)));

        Assert.Empty(await LookAsync(bench));
        Assert.Single(await LookAsync(bench));
    }

    [Fact]
    public async Task Finding_is_repeated_at_the_next_round_until_the_chat_is_stopped()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();
        bench.Gateway.Presence[Bench.Chat] = ChatPresence.Deleted;
        await LookAsync(bench);
        Assert.Single(await LookAsync(bench));

        IReadOnlyList<IncomingUpdate> again = await LookAsync(bench);
        await bench.RecordAsync([.. again]);

        Assert.Single(again);
        Assert.Empty(await LookAsync(bench));
        Assert.Equal(3, bench.Gateway.Asked.Count);
    }

    [Fact]
    public async Task Round_over_many_chats_is_spread_over_several_calls()
    {
        using var bench = new Bench();
        await bench.StartWithChatAsync();
        await bench.RecordAsync([.. Enumerable.Range(1, 6).Select(number => Bench.Added(new ChatId(-100 - number), $"Чат {number}", Bench.Admin))]);

        await bench.Presence.DueAsync(CancellationToken.None);
        Assert.Equal(5, bench.Gateway.Asked.Count);
        await bench.Presence.DueAsync(CancellationToken.None);
        await bench.Presence.DueAsync(CancellationToken.None);

        Assert.Equal(7, bench.Gateway.Asked.Distinct().Count());
        Assert.Equal(7, bench.Gateway.Asked.Count);
    }

    /// <summary>One look at every chat, a period after the previous one.</summary>
    private static async Task<IReadOnlyList<IncomingUpdate>> LookAsync(Bench bench)
    {
        IReadOnlyList<IncomingUpdate> found = await bench.Presence.DueAsync(CancellationToken.None);
        bench.Clock.Advance(Period);
        return found;
    }
}
