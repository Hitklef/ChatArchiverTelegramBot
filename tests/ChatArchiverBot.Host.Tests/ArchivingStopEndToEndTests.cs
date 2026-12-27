using ChatArchiverBot.Infrastructure.Tests.Support;
using ChatArchiverBot.Infrastructure.Tests.Telegram;

namespace ChatArchiverBot.Host.Tests;

public sealed class ArchivingStopEndToEndTests : IDisposable
{
    private static readonly TimeSpan Period = TimeSpan.FromMinutes(30);
    private static readonly string Added = Updates.BotAdded(Updates.Admin);

    private readonly Service _service = new();

    public void Dispose() => _service.Dispose();

    [Fact]
    public async Task Administrator_who_added_the_bot_removes_it_without_any_notice()
    {
        await _service.StartAsync();
        await _service.PollAsync(Added);

        await _service.PollAsync(Updates.BotRemoved(Updates.Admin));

        Assert.Empty(_service.Telegram.BodiesOf("sendMessage"));
        Assert.Contains(_service.Logs.Lines, line => line.Contains("ArchivingStopped", StringComparison.Ordinal) && line.Contains("RemovedByAdder", StringComparison.Ordinal));
        Assert.Contains("\"bot_removed\"", (await _service.DeliverAsync())[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Somebody_else_removes_the_bot_and_the_administrators_learn_who_when_and_where()
    {
        await _service.StartAsync();
        await _service.PollAsync(Added);

        await _service.PollAsync(Updates.BotRemoved(Updates.Stranger));

        Assert.Equal(
            "🛑 Запис чату зупинено: «ЖК Соняшник» (-1001234)\n"
            + "Коли: 14.12.2026 09:00\n"
            + "Причина: бота вилучив користувач Хтось (id 99).\n"
            + "Архів збережено. Запис відновиться, коли бота знову додасть адміністратор.",
            Service.TextOf(Assert.Single(_service.Telegram.BodiesOf("sendMessage"))));
        Assert.Contains(_service.Logs.Lines, line => line.Contains("ArchivingStopped", StringComparison.Ordinal) && line.Contains("UserId=99", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Deleted_chat_is_noticed_at_the_second_look_and_stopped_with_its_reason()
    {
        await _service.StartAsync();
        await _service.PollAsync(Added);
        _service.Telegram.MembershipFails(403, "Forbidden: the group chat was deleted");

        await LaterAsync();
        Assert.Empty(_service.Telegram.BodiesOf("sendMessage"));
        await LaterAsync();

        string notice = Service.TextOf(Assert.Single(_service.Telegram.BodiesOf("sendMessage")));
        Assert.Contains("«ЖК Соняшник»", notice, StringComparison.Ordinal);
        Assert.Contains("Причина: чат видалено.", notice, StringComparison.Ordinal);
        Assert.Contains(_service.Logs.Lines, line => line.Contains("ArchivingStopped", StringComparison.Ordinal) && line.Contains("ChatDeleted", StringComparison.Ordinal));
        Assert.Contains("\"bot_removed\"", _service.MessageLines()[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bot_that_left_without_an_update_is_stopped_as_a_lost_membership()
    {
        await _service.StartAsync();
        await _service.PollAsync(Added);
        _service.Telegram.MembershipIs("left");

        await LaterAsync();
        await LaterAsync();

        Assert.Contains("бот більше не учасник чату", Service.TextOf(Assert.Single(_service.Telegram.BodiesOf("sendMessage"))), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Finding_without_updates_confirms_nothing_to_telegram()
    {
        await _service.StartAsync();
        await _service.PollAsync(Added);
        string confirmed = _service.Telegram.BodiesOf("getUpdates").Last();
        _service.Telegram.MembershipFails(403, "Forbidden: the group chat was deleted");
        await LaterAsync();
        await LaterAsync();

        await _service.PollAsync();

        string[] asked = [.. _service.Telegram.BodiesOf("getUpdates")];
        Assert.Equal(asked[^1], asked[^2]);
        Assert.NotEqual(confirmed, asked[^1]);
    }

    [Fact]
    public async Task Check_that_gets_no_answer_stops_nothing_and_the_updates_are_still_written()
    {
        await _service.StartAsync();
        await _service.PollAsync(Added);
        _service.Telegram.MembershipFails(502, "Bad Gateway");

        for (int look = 0; look < 3; look++)
        {
            _service.Clock.Now += Period;
            await _service.PollAsync(Updates.Text(look + 1, Sample.At(14, 9, 14), "текст"));
        }

        Assert.Equal(4, _service.MessageLines().Length);
        Assert.Empty(_service.Telegram.BodiesOf("sendMessage"));
    }

    [Fact]
    public async Task Chat_is_not_asked_about_more_often_than_the_period()
    {
        await _service.StartAsync();
        await _service.PollAsync(Added);

        await _service.PollAsync();
        await _service.PollAsync();
        _service.Clock.Now += Period;
        await _service.PollAsync();

        Assert.Single(_service.Telegram.BodiesOf("getChatMember"));
    }

    /// <summary>The next request to Telegram, a period after the previous one, with no updates in its answer.</summary>
    private Task<TimeSpan> LaterAsync()
    {
        _service.Clock.Now += Period;
        return _service.PollAsync();
    }
}
