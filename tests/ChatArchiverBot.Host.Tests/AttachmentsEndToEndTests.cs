using ChatArchiverBot.Infrastructure.Tests.Support;
using ChatArchiverBot.Infrastructure.Tests.Telegram;

namespace ChatArchiverBot.Host.Tests;

public sealed class AttachmentsEndToEndTests : IDisposable
{
    private const string Place = "Документи/2026-12/Кошторис_плита (5).xlsx";
    private static readonly byte[] Sheet = [80, 75, 3, 4, 20, 0, 6, 0];
    private static readonly string Added = Updates.BotAdded(Updates.Admin);

    private readonly Service _service = new();

    public void Dispose() => _service.Dispose();

    [Fact]
    public async Task Document_of_a_message_reaches_the_archive_under_the_place_its_line_names()
    {
        _service.Telegram.Files["d"] = Sheet;
        await _service.StartAsync();
        await _service.PollAsync(Added, Document("d", Sheet.Length));

        string[] lines = await _service.DeliverAsync();
        string[] outcomes = await _service.FetchAsync();

        using var line = System.Text.Json.JsonDocument.Parse(lines[^1]);
        Assert.Equal(Place, line.RootElement.GetProperty("file").GetProperty("path").GetString());
        Assert.Equal(Sheet, await File.ReadAllBytesAsync(OnDisk(Place), TestContext.Current.CancellationToken));
        using var outcome = System.Text.Json.JsonDocument.Parse(Assert.Single(outcomes));
        Assert.Equal("saved", outcome.RootElement.GetProperty("status").GetString());
        Assert.Equal(Place, outcome.RootElement.GetProperty("path").GetString());
        Assert.Equal(Sheet.Length, outcome.RootElement.GetProperty("size").GetInt64());
        Assert.Empty(_service.Telegram.BodiesOf("sendMessage"));
    }

    [Fact]
    public async Task Restart_between_the_line_and_the_file_still_brings_the_file()
    {
        _service.Telegram.Files["d"] = Sheet;
        await _service.StartAsync();
        await _service.PollAsync(Added, Document("d", Sheet.Length));
        await _service.DeliverAsync();

        await _service.RestartAsync();
        await _service.FetchAsync();

        Assert.Equal(Sheet, await File.ReadAllBytesAsync(OnDisk(Place), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task File_telegram_refuses_is_told_to_the_administrator_without_its_name()
    {
        await _service.StartAsync();
        await _service.PollAsync(Added, Document("gone", 100));
        await _service.DeliverAsync();

        string[] outcomes = await _service.FetchAsync();

        Assert.Contains("\"status\":\"failed\"", Assert.Single(outcomes), StringComparison.Ordinal);
        string notice = Service.TextOf(_service.Telegram.BodiesOf("sendMessage").Last());
        Assert.Contains("№5", notice, StringComparison.Ordinal);
        Assert.DoesNotContain("Кошторис", notice, StringComparison.Ordinal);
        Assert.DoesNotContain(FakeTelegram.Token, string.Join('\n', _service.Logs.Lines), StringComparison.Ordinal);
    }

    private static string Document(string fileId, int size) =>
        Updates.Message(
            5,
            Sample.At(14, 9, 45),
            $$""" "document":{"file_id":"{{fileId}}","file_unique_id":"du","file_name":"Кошторис_плита.xlsx","file_size":{{size}}} """);

    private string OnDisk(string place) => Path.Combine([_service.ArchiveFolder, .. place.Split('/')]);
}
