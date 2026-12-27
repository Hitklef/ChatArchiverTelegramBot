using ChatArchiverBot.Domain.Chats;
using ChatArchiverBot.Infrastructure.Tests.Support;
using ChatArchiverBot.Infrastructure.Tests.Telegram;

namespace ChatArchiverBot.Host.Tests;

public sealed class AdministrationEndToEndTests : IDisposable
{
    private const string Office = """{"id":-2002,"type":"supergroup","title":"Офіс"}""";
    private const long Olena = 42;

    private readonly Service _service = new();

    public void Dispose() => _service.Dispose();

    [Fact]
    public async Task Administrator_added_in_the_private_chat_adds_the_bot_to_a_chat_without_a_restart()
    {
        await _service.StartAsync();

        await _service.PollAsync(Updates.Command(Updates.Admin, "/addadmin 42 Олена Коваль"));
        await _service.PollAsync(Updates.BotAdded(Olena), Updates.Text(1, Sample.At(14, 9, 14), "перше"));

        Assert.Equal(new UserId(Olena), Assert.Single(_service.Administrators.Rows).Id);
        Assert.Empty(_service.Telegram.BodiesOf("leaveChat"));
        Assert.Equal(2, _service.MessageLines().Length);
        Assert.Contains(_service.Telegram.BodiesOf("sendMessage").Select(Service.TextOf), text => text.StartsWith("Додано: Олена Коваль (ID 42)", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Removed_administrator_cannot_add_the_bot_any_more_and_the_chat_added_before_is_still_archived()
    {
        await _service.StartAsync();
        await _service.PollAsync(Updates.Command(Updates.Admin, "/addadmin 42 Олена"));
        await _service.PollAsync(Updates.BotAdded(Olena));

        await _service.PollAsync(Updates.Command(Updates.Admin, "/deladmin 42"));
        await _service.PollAsync(Updates.BotAdded(Olena, chat: Office), Updates.Text(1, Sample.At(14, 9, 14), "далі"));

        Assert.Empty(_service.Administrators.Rows);
        Assert.Contains("-2002", Assert.Single(_service.Telegram.BodiesOf("leaveChat")), StringComparison.Ordinal);
        Assert.Equal(2, _service.MessageLines().Length);
    }

    [Fact]
    public async Task Stranger_in_the_private_chat_gets_no_answer_and_the_update_is_confirmed()
    {
        await _service.StartAsync();

        await _service.PollAsync(Updates.Command(Updates.Stranger, "/addadmin 99"), Updates.Command(Updates.Stranger, "/admins"));
        await _service.PollAsync();

        Assert.Empty(_service.Telegram.BodiesOf("sendMessage"));
        Assert.Empty(_service.Administrators.Rows);
        Assert.Contains("\"offset\":", _service.Telegram.BodiesOf("getUpdates").Last(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Button_asks_for_one_user_who_is_not_a_bot_and_the_choice_makes_an_administrator()
    {
        await _service.StartAsync();
        await _service.PollAsync(Updates.Command(Updates.Admin, "/addadmin"));
        string asked = _service.Telegram.BodiesOf("sendMessage").Last();
        using var body = System.Text.Json.JsonDocument.Parse(asked);
        System.Text.Json.JsonElement request = body.RootElement.GetProperty("reply_markup").GetProperty("keyboard")[0][0].GetProperty("request_users");

        string shared = $$""" "users_shared":{"request_id":{{request.GetProperty("request_id").GetInt32()}},"users":[{"user_id":42,"first_name":"Олена","last_name":"Коваль"}]} """;
        await _service.PollAsync(Updates.Private(Updates.Admin, shared));

        Assert.False(request.GetProperty("user_is_bot").GetBoolean());
        Assert.Equal("Олена Коваль", Assert.Single(_service.Administrators.Rows).Name);
    }

    [Fact]
    public async Task Administrators_survive_a_restart_and_a_database_that_is_away_at_start()
    {
        await _service.StartAsync();
        await _service.PollAsync(Updates.Command(Updates.Admin, "/addadmin 42 Олена"));
        _service.Administrators.IsDown = true;

        await _service.RestartAsync();
        await _service.PollAsync(Updates.BotAdded(Olena));
        await _service.PollAsync(Updates.Command(Olena, "/addadmin 43 Петро"));

        Assert.Empty(_service.Telegram.BodiesOf("leaveChat"));
        Assert.Contains("База зараз недоступна", Service.TextOf(_service.Telegram.BodiesOf("sendMessage").Last()), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Command_text_and_names_do_not_reach_the_log()
    {
        await _service.StartAsync();

        await _service.PollAsync(Updates.Command(Updates.Admin, "/addadmin 42 Таємне Ім'я"));
        await _service.PollAsync(Updates.Command(Updates.Admin, "/deladmin 42"));

        string log = string.Join('\n', _service.Logs.Lines);
        Assert.Contains("AdministratorAdded", log, StringComparison.Ordinal);
        Assert.Contains("AdministratorRemoved", log, StringComparison.Ordinal);
        Assert.DoesNotContain("Таємне", log, StringComparison.Ordinal);
        Assert.DoesNotContain("/addadmin", log, StringComparison.Ordinal);
    }
}
