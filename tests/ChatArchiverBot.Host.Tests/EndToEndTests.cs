using ChatArchiverBot.Application.Chats;
using ChatArchiverBot.Domain.Chats;
using ChatArchiverBot.Infrastructure.Tests.Support;
using ChatArchiverBot.Infrastructure.Tests.Telegram;

namespace ChatArchiverBot.Host.Tests;

public sealed class EndToEndTests : IDisposable
{
    private const string Photo = """ "photo":[{"file_id":"p","file_unique_id":"pu","width":1280,"height":960,"file_size":90000}] """;

    private static readonly string Added = Updates.BotAdded(Updates.Admin);

    private static readonly string[] Morning =
    [
        Updates.Text(1, Sample.At(14, 9, 14), "Бетон привезли, 3 машини."),
        Updates.Message(
            2,
            Sample.At(14, 9, 20),
            $$""" "text":"Накладні сфотографуйте.","reply_to_message":{"message_id":1,"date":{{Updates.Unix(Sample.At(14, 9, 14))}},"chat":{{Updates.Group}},"from":{{Updates.Ivan}},"text":"Бетон привезли, 3 машини."} """),
        Updates.Message(3, Sample.At(14, 9, 31), $""" "media_group_id":"g1","caption":"Накладні на бетон",{Photo} """),
    ];

    private static readonly string[] Later =
    [
        Updates.Message(4, Sample.At(14, 9, 31), $""" "media_group_id":"g1",{Photo} """),
        Updates.Message(5, Sample.At(14, 9, 45), """ "document":{"file_id":"d","file_unique_id":"du","file_name":"Кошторис_плита.xlsx","file_size":188416} """),
        Updates.Message(1, Sample.At(14, 9, 14), $$""" "edit_date":{{Updates.Unix(Sample.At(14, 10, 2))}},"text":"Бетон привезли, 4 машини." """, kind: "edited_message"),
        Updates.Message(6, Sample.At(14, 10, 15), """ "new_chat_members":[{"id":20,"is_bot":false,"first_name":"Марія","last_name":"Бондар"}] """),
    ];

    private readonly Service _service = new();

    public void Dispose() => _service.Dispose();

    [Fact]
    public async Task Updates_reach_the_month_file_of_the_archive_in_the_order_they_came()
    {
        await _service.StartAsync();

        await _service.PollAsync([Added, .. Morning]);
        string[] first = await _service.DeliverAsync();
        await _service.PollAsync(Later);
        string[] all = await _service.DeliverAsync();

        Assert.Equal(4, first.Length);
        Assert.Equal(all, _service.MessageLines());
        Assert.Equal([null, 1L, 2L, 3L, 4L, 5L, 1L, 6L], all.Select(MessageId));
        using var line = System.Text.Json.JsonDocument.Parse(all[1]);
        Assert.Equal("m:-1001234:1", line.RootElement.GetProperty("key").GetString());
        Assert.Equal("Бетон привезли, 3 машини.", line.RootElement.GetProperty("text").GetString());
        Assert.Equal("Іван Петренко", line.RootElement.GetProperty("from").GetProperty("name").GetString());
        Assert.Equal(Sample.At(14, 9, 14), line.RootElement.GetProperty("date").GetDateTimeOffset());
    }

    [Fact]
    public async Task Restart_in_the_middle_of_the_stream_repeats_lines_under_their_keys_and_loses_none()
    {
        await _service.StartAsync();
        await _service.PollAsync([Added, .. Morning]);

        // The process dies with the queue undelivered, and the answer to the last request never arrived: Telegram sends the batch again.
        await _service.RestartAsync();
        await _service.PollAsync([Added, .. Morning]);
        await _service.PollAsync(Later);
        string[] delivered = await _service.DeliverAsync();

        Assert.Equal([null, 1L, 2L, 3L, null, 1L, 2L, 3L, 4L, 5L, 1L, 6L], delivered.Select(MessageId));
        Assert.Equal(8, delivered.Select(Key).Distinct().Count());
    }

    [Fact]
    public async Task Archive_out_of_reach_keeps_the_queue_until_it_is_back()
    {
        await _service.StartAsync();
        await _service.PollAsync([Added, .. Morning]);
        string blocker = Path.Combine(_service.Root, "archive");
        await File.WriteAllTextAsync(blocker, string.Empty, TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<IOException>(_service.DeliverAsync);
        await _service.PollAsync(Later);
        File.Delete(blocker);
        string[] delivered = await _service.DeliverAsync();

        Assert.Equal([null, 1L, 2L, 3L, 4L, 5L, 1L, 6L], delivered.Select(MessageId));
    }

    [Fact]
    public async Task Next_request_confirms_a_batch_only_after_it_is_on_disk()
    {
        await _service.StartAsync();
        await _service.PollAsync(Added, Morning[0]);
        int linesBeforeTheNextRequest = _service.MessageLines().Length;

        await _service.PollAsync();

        string[] requests = [.. _service.Telegram.BodiesOf("getUpdates")];
        Assert.Equal(2, linesBeforeTheNextRequest);
        Assert.DoesNotContain("\"offset\"", requests[0], StringComparison.Ordinal);
        Assert.Contains("\"offset\":", requests[1], StringComparison.Ordinal);
        Assert.Contains("\"allowed_updates\":[\"message\",\"edited_message\",\"my_chat_member\"]", requests[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Batch_that_could_not_be_written_is_not_confirmed_and_is_written_on_the_retry()
    {
        await _service.StartAsync();
        await _service.PollAsync(Added);
        string january = Path.Combine(_service.QueueFolder, "0000000002.2027-01.open");
        Directory.CreateDirectory(january);
        string[] batch = [Updates.Text(50, Sample.At(14, 9, 14).AddMonths(1), "січень")];
        _service.Clock.Now = Sample.At(14, 12, 0).AddMonths(1);

        TimeSpan pause = await _service.PollAsync(batch);
        Directory.Delete(january);
        await _service.PollAsync(batch);
        await _service.PollAsync();

        string[] requests = [.. _service.Telegram.BodiesOf("getUpdates")];
        Assert.True(pause > TimeSpan.Zero);
        Assert.Equal(requests[1], requests[2]);
        Assert.NotEqual(requests[2], requests[3]);
        Assert.Contains("січень", _service.MessageLines()[^1], StringComparison.Ordinal);
        Assert.Equal(2, _service.Telegram.BodiesOf("sendMessage").Count());
    }

    [Fact]
    public async Task Stranger_adding_the_bot_makes_it_leave_and_nothing_is_archived()
    {
        await _service.StartAsync();

        await _service.PollAsync(Updates.BotAdded(Updates.Stranger));

        Assert.Contains("-1001234", Assert.Single(_service.Telegram.BodiesOf("leaveChat")), StringComparison.Ordinal);
        Assert.Empty(_service.MessageLines());
    }

    [Fact]
    public async Task Anonymous_administrator_cannot_add_the_bot()
    {
        await _service.StartAsync();

        await _service.PollAsync(Updates.BotAdded(Updates.Admin, byBot: true));

        Assert.Single(_service.Telegram.BodiesOf("leaveChat"));
        Assert.Empty(_service.MessageLines());
    }

    [Fact]
    public async Task Hundred_messages_from_an_unregistered_group_give_one_alert()
    {
        await _service.StartAsync();

        await _service.PollAsync([.. Enumerable.Range(1, 100).Select(id => Updates.Text(id, Sample.At(14, 9, 14), "чужий чат"))]);

        string alert = Service.TextOf(Assert.Single(_service.Telegram.BodiesOf("sendMessage")));
        Assert.Contains("ЖК Соняшник", alert, StringComparison.Ordinal);
        Assert.DoesNotContain("чужий чат", alert, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Private_chat_is_ignored_and_still_confirmed()
    {
        await _service.StartAsync();
        await _service.PollAsync(Added);

        await _service.PollAsync(Updates.Text(1, Sample.At(14, 9, 14), "особисте", """{"id":11,"type":"private","first_name":"Іван"}"""));
        await _service.PollAsync();

        Assert.Single(_service.MessageLines());
        Assert.NotEqual(_service.Telegram.BodiesOf("getUpdates").ElementAt(1), _service.Telegram.BodiesOf("getUpdates").ElementAt(2));
    }

    [Fact]
    public async Task Second_process_with_the_same_token_is_reported_at_once()
    {
        await _service.StartAsync();
        _service.Telegram.NextError(409);

        TimeSpan pause = await _service.PollAsync();

        Assert.Equal(TimeSpan.FromMinutes(1), pause);
        Assert.Single(_service.Telegram.BodiesOf("sendMessage"));
    }

    [Fact]
    public async Task Telegram_names_the_pause_when_it_is_asked_too_often()
    {
        await _service.StartAsync();
        _service.Telegram.NextError(429, """{"retry_after":7}""");

        Assert.Equal(TimeSpan.FromSeconds(7), await _service.PollAsync());
        Assert.Empty(_service.Telegram.BodiesOf("sendMessage"));
    }

    [Fact]
    public async Task Silent_telegram_means_growing_pauses_and_an_alert_only_when_it_lasts()
    {
        await _service.StartAsync();
        var pauses = new List<TimeSpan>();
        for (int attempt = 0; attempt < 3; attempt++)
        {
            _service.Telegram.NextNetworkFailure();
            pauses.Add(await _service.PollAsync());
        }

        int alertsWhileShort = _service.Telegram.BodiesOf("sendMessage").Count();
        _service.Clock.Now += TimeSpan.FromMinutes(6);
        _service.Telegram.NextNetworkFailure();
        await _service.PollAsync();
        int alertsWhenLasting = _service.Telegram.BodiesOf("sendMessage").Count();
        await _service.PollAsync();

        Assert.Equal([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)], pauses);
        Assert.Equal((0, 1, 2), (alertsWhileShort, alertsWhenLasting, _service.Telegram.BodiesOf("sendMessage").Count()));
    }

    [Fact]
    public async Task Neither_the_token_nor_the_text_of_messages_reaches_the_log()
    {
        await _service.StartAsync();
        await _service.PollAsync([Added, .. Morning]);
        await _service.PollAsync(Later);
        _service.Telegram.NextNetworkFailure();
        await _service.PollAsync();
        _service.Telegram.NextError(409);
        await _service.PollAsync();
        await _service.PollAsync(Updates.Text(70, Sample.At(14, 9, 14), "чужий чат", """{"id":-999,"type":"group","title":"Інша група"}"""));
        await _service.DeliverAsync();

        string log = string.Join('\n', _service.Logs.Lines);
        Assert.NotEmpty(_service.Logs.Lines);
        Assert.DoesNotContain(FakeTelegram.Token, log, StringComparison.Ordinal);
        Assert.DoesNotContain("TEST-TOKEN", log, StringComparison.Ordinal);
        Assert.DoesNotContain("Бетон привезли", log, StringComparison.Ordinal);
        Assert.DoesNotContain("Накладні", log, StringComparison.Ordinal);
        Assert.DoesNotContain("чужий чат", log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Registration_whose_save_failed_is_saved_by_the_retry_and_survives_a_restart()
    {
        await _service.StartAsync();
        string blocker = Path.Combine(_service.Root, "state", "chats.json.tmp");
        Directory.CreateDirectory(blocker);

        TimeSpan pause = await _service.PollAsync(Added);
        Directory.Delete(blocker);
        await _service.PollAsync(Added);
        await _service.RestartAsync();
        await _service.PollAsync(Morning[0]);

        Assert.True(pause > TimeSpan.Zero);
        Assert.Equal(2, _service.MessageLines().Length);
        Assert.Empty(_service.Telegram.BodiesOf("leaveChat"));
    }

    [Fact]
    public async Task One_answer_between_conflicts_does_not_end_the_conflict()
    {
        await _service.StartAsync();
        _service.Telegram.NextError(409);
        await _service.PollAsync();

        await _service.PollAsync();
        int alertsWhileTakingTurns = _service.Telegram.BodiesOf("sendMessage").Count();
        _service.Clock.Now += TimeSpan.FromMinutes(11);
        await _service.PollAsync();

        Assert.Equal((1, 2), (alertsWhileTakingTurns, _service.Telegram.BodiesOf("sendMessage").Count()));
    }

    [Fact]
    public async Task Lost_state_folder_does_not_take_the_chats_with_it()
    {
        await _service.StartAsync();
        await _service.PollAsync([Added, .. Morning]);
        await _service.DeliverAsync();
        _service.Backup.Chats.Add(new ArchivedChatState(
            Sample.Folder, Sample.Chat, [], "ЖК Соняшник", new UserId(1), Sample.At(14, 9, 0), true));
        await _service.StopAsync();
        _service.LoseState();

        await _service.RestartAsync();
        await _service.PollAsync(Later);
        string[] delivered = await _service.DeliverAsync();

        Assert.Equal([null, 1L, 2L, 3L, 4L, 5L, 1L, 6L], delivered.Select(MessageId));
        Assert.Empty(_service.Telegram.BodiesOf("sendMessage"));
        Assert.Contains(_service.Logs.Lines, line => line.Contains("RegistryRestored", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Lost_state_folder_with_the_database_out_of_reach_takes_no_updates_until_it_is_back()
    {
        await _service.StartAsync();
        await _service.PollAsync(Added);
        _service.Backup.Chats.Add(new ArchivedChatState(
            Sample.Folder, Sample.Chat, [], "ЖК Соняшник", new UserId(1), Sample.At(14, 9, 0), true));
        await _service.StopAsync();
        _service.LoseState();
        _service.Backup.IsDown = true;

        await Assert.ThrowsAsync<RegistryUnavailableException>(_service.RestartAsync);
        string alert = Service.TextOf(Assert.Single(_service.Telegram.BodiesOf("sendMessage")));
        _service.Backup.IsDown = false;
        await _service.StartAsync();
        await _service.PollAsync(Morning[0]);

        Assert.Contains("Файл реєстру чатів зник", alert, StringComparison.Ordinal);
        Assert.Equal([1L], _service.MessageLines().Select(MessageId));
    }

    private static long? MessageId(string line)
    {
        using var document = System.Text.Json.JsonDocument.Parse(line);
        return document.RootElement.TryGetProperty("msg_id", out System.Text.Json.JsonElement id) ? id.GetInt64() : null;
    }

    private static string? Key(string line)
    {
        using var document = System.Text.Json.JsonDocument.Parse(line);
        return document.RootElement.GetProperty("key").GetString();
    }
}
