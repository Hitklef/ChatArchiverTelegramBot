using ChatArchiverBot.Domain.Archive;
using ChatArchiverBot.Domain.Chats;
using ChatArchiverBot.Infrastructure.Outbox;
using ChatArchiverBot.Infrastructure.Tests.Support;

namespace ChatArchiverBot.Infrastructure.Tests.Outbox;

public sealed class AttachmentDeliveryTests : IDisposable
{
    private const string Place = "Документи/2026-12/Договір (5).pdf";
    private static readonly byte[] Content = [1, 2, 3, 4, 5, 6, 7];
    private static readonly FolderName Other = FolderName.From("Склад", 140);
    private readonly QueueBench _bench = new();

    public AttachmentDeliveryTests()
    {
        _bench.Source.Files["file-id"] = Content;
    }

    public void Dispose() => _bench.Dispose();

    [Fact]
    public async Task File_is_fetched_and_put_where_its_entry_says()
    {
        await _bench.ArchiveAsync(Contract());

        Assert.Equal(Content, await File.ReadAllBytesAsync(_bench.Archived(Place), TestContext.Current.CancellationToken));
        Assert.Equal([$"saved {Place}"], _bench.Outcomes());
        Assert.Equal(["0000000001.2026-12.sent"], _bench.Workspace.QueueFiles());
        Assert.Empty(_bench.Workspace.Notifier.Sent);
    }

    [Fact]
    public async Task Entry_in_the_month_file_names_the_place_of_its_file()
    {
        await _bench.ArchiveAsync(Contract());

        ArchiveEntry delivered = Assert.Single(EntryFile.Read(_bench.Workspace.MessagesFile));
        Assert.Equal(Place, delivered.Content!.File!.Path);
    }

    [Fact]
    public async Task Lines_without_a_file_leave_no_list_and_wake_nobody()
    {
        _bench.Queue(Sample.Text(1, Sample.At(14, 10, 0), Sample.Ivan, "Привіт"), Sample.Photo(2, Sample.At(14, 10, 1), Sample.Ivan));

        await _bench.DeliverAsync();
        await _bench.FetchAsync();

        Assert.Equal(["0000000001.2026-12.sent"], _bench.Workspace.QueueFiles());
        Assert.Null(_bench.Signals.Attachments.PendingSince);
        Assert.Empty(_bench.Source.Asked);
    }

    [Fact]
    public async Task Delivery_of_lines_with_files_wakes_the_fetching()
    {
        _bench.Queue(Contract());

        await _bench.DeliverAsync();

        Assert.Equal(["0000000001.2026-12.files", "0000000001.2026-12.sent"], _bench.Workspace.QueueFiles());
        Assert.NotNull(_bench.Signals.Attachments.PendingSince);
    }

    [Fact]
    public async Task List_waits_while_its_piece_may_still_be_delivered_again()
    {
        _bench.Queue(Contract());
        await _bench.DeliverAsync();
        string sent = Path.Combine(_bench.Workspace.QueueFolder, "0000000001.2026-12.sent");
        File.Move(sent, Path.ChangeExtension(sent, ".jsonl"));

        await _bench.FetchAsync();

        Assert.Empty(_bench.Source.Asked);
        Assert.Contains("0000000001.2026-12.files", _bench.Workspace.QueueFiles());
    }

    [Fact]
    public async Task Piece_delivered_a_second_time_leaves_one_list_and_its_files_are_fetched_once()
    {
        _bench.Queue(Contract());
        await _bench.DeliverAsync();
        string sent = Path.Combine(_bench.Workspace.QueueFolder, "0000000001.2026-12.sent");
        File.Move(sent, Path.ChangeExtension(sent, ".jsonl"));

        await _bench.DeliverAsync();
        await _bench.FetchAsync();
        await _bench.FetchAsync();

        Assert.Equal(["file-id"], _bench.Source.Asked);
        Assert.Equal([$"saved {Place}"], _bench.Outcomes());
        Assert.Equal(["0000000001.2026-12.sent"], _bench.Workspace.QueueFiles());
    }

    [Fact]
    public async Task File_already_in_the_archive_in_full_is_neither_fetched_nor_written_again()
    {
        Put(Place, Content);

        await _bench.ArchiveAsync(Contract());

        Assert.Empty(_bench.Source.Asked);
        Assert.Empty(_bench.Archive.Writes);
        Assert.Equal([$"saved {Place}"], _bench.Outcomes());
    }

    [Fact]
    public async Task File_an_interrupted_run_left_is_written_over_from_the_start()
    {
        Put(Place, [9, 9, 9]);

        await _bench.ArchiveAsync(Contract());

        Assert.Equal(Content, await File.ReadAllBytesAsync(_bench.Archived(Place), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Complete_file_of_a_size_telegram_did_not_tell_is_not_written_again()
    {
        Put(Place, Content);

        await _bench.ArchiveAsync(Sample.Document(5, "Договір.pdf", size: null));

        Assert.Equal(["file-id"], _bench.Source.Asked);
        Assert.Empty(_bench.Archive.Writes);
        Assert.Equal([$"saved {Place}"], _bench.Outcomes());
    }

    [Fact]
    public async Task File_bigger_than_telegram_gives_is_not_asked_for_and_is_reported()
    {
        await _bench.ArchiveAsync(Sample.Document(5, "Договір.pdf", AttachmentDelivery.SizeLimit + 1));

        Assert.Empty(_bench.Source.Asked);
        Assert.Equal([$"too_large {Place}"], _bench.Outcomes());
        Assert.Contains("№5", Assert.Single(_bench.Workspace.Notifier.Sent), StringComparison.Ordinal);
        Assert.DoesNotContain("Договір", _bench.Workspace.Notifier.Sent[0], StringComparison.Ordinal);
        Assert.Equal(["0000000001.2026-12.sent"], _bench.Workspace.QueueFiles());
    }

    [Fact]
    public async Task File_telegram_refuses_for_good_is_reported_and_does_not_stop_the_chat()
    {
        _bench.Source.Refusal = "400: Bad Request: file is too big";

        await _bench.ArchiveAsync(Contract());

        Assert.Equal([$"failed {Place}"], _bench.Outcomes());
        Assert.Contains("file is too big", Assert.Single(_bench.Workspace.Notifier.Sent), StringComparison.Ordinal);
        Assert.False(File.Exists(_bench.Archived(Place)));
        Assert.Equal(["0000000001.2026-12.sent"], _bench.Workspace.QueueFiles());
    }

    [Fact]
    public async Task Telegram_not_answering_keeps_the_list_and_the_next_pass_fetches_the_file()
    {
        _bench.Source.IsDown = true;
        _bench.Queue(Contract());
        await _bench.DeliverAsync();
        await Assert.ThrowsAsync<IOException>(_bench.FetchAsync);
        Assert.Contains("0000000001.2026-12.files", _bench.Workspace.QueueFiles());
        Assert.Empty(_bench.Outcomes());

        _bench.Source.IsDown = false;
        await _bench.FetchAsync();

        Assert.Equal([$"saved {Place}"], _bench.Outcomes());
        Assert.Equal(["0000000001.2026-12.sent"], _bench.Workspace.QueueFiles());
    }

    [Fact]
    public async Task File_is_given_up_only_after_telegram_failed_for_it_a_whole_day()
    {
        _bench.Source.IsDown = true;
        _bench.Queue(Contract());
        await _bench.DeliverAsync();
        await FailEveryHalfHourAsync(TimeSpan.FromHours(24));
        Assert.Empty(_bench.Outcomes());

        _bench.Workspace.Clock.Now += TimeSpan.FromMinutes(30);
        await _bench.FetchAsync();

        Assert.Equal([$"failed {Place}"], _bench.Outcomes());
        Assert.Contains("gave_up", Assert.Single(_bench.Workspace.Notifier.Sent), StringComparison.Ordinal);
        Assert.Equal(["0000000001.2026-12.sent"], _bench.Workspace.QueueFiles());
    }

    [Fact]
    public async Task Old_message_is_not_given_up_at_the_first_failure_of_telegram()
    {
        _bench.Queue(Contract());
        await _bench.DeliverAsync();
        _bench.Workspace.Clock.Now += TimeSpan.FromDays(3);
        _bench.Source.IsDown = true;

        await Assert.ThrowsAsync<IOException>(_bench.FetchAsync);

        Assert.Empty(_bench.Outcomes());
        Assert.Contains("0000000001.2026-12.files", _bench.Workspace.QueueFiles());
    }

    [Fact]
    public async Task Archive_out_of_reach_never_costs_a_file_however_long_it_lasts()
    {
        _bench.Queue(Contract());
        await _bench.DeliverAsync();
        _bench.Archive.Refused = "Документи";
        await Assert.ThrowsAsync<IOException>(_bench.FetchAsync);
        _bench.Workspace.Clock.Now += TimeSpan.FromDays(3);
        await Assert.ThrowsAsync<IOException>(_bench.FetchAsync);
        Assert.Empty(_bench.Outcomes());

        _bench.Archive.Refused = null;
        await _bench.FetchAsync();

        Assert.Equal(Content, await File.ReadAllBytesAsync(_bench.Archived(Place), TestContext.Current.CancellationToken));
        Assert.Equal([$"saved {Place}"], _bench.Outcomes());
    }

    [Fact]
    public async Task Time_the_archive_was_out_of_reach_does_not_count_against_telegram()
    {
        _bench.Source.IsDown = true;
        _bench.Queue(Contract());
        await _bench.DeliverAsync();
        await Assert.ThrowsAsync<IOException>(_bench.FetchAsync);
        _bench.Archive.Refused = "Документи";
        _bench.Workspace.Clock.Now += TimeSpan.FromHours(25);
        await Assert.ThrowsAsync<IOException>(_bench.FetchAsync);

        _bench.Archive.Refused = null;
        await Assert.ThrowsAsync<IOException>(_bench.FetchAsync);

        Assert.Empty(_bench.Outcomes());
        Assert.Contains("0000000001.2026-12.files", _bench.Workspace.QueueFiles());
    }

    [Fact]
    public async Task Local_disk_that_takes_no_bytes_never_costs_a_file_however_long_it_lasts()
    {
        _bench.Source.DiskRefuses = true;
        _bench.Queue(Contract());
        await _bench.DeliverAsync();
        await FailEveryHalfHourAsync(TimeSpan.FromHours(30));
        Assert.Empty(_bench.Outcomes());

        _bench.Source.DiskRefuses = false;
        await _bench.FetchAsync();

        Assert.Equal(Content, await File.ReadAllBytesAsync(_bench.Archived(Place), TestContext.Current.CancellationToken));
        Assert.Equal([$"saved {Place}"], _bench.Outcomes());
    }

    [Fact]
    public async Task Chat_whose_files_cannot_be_fetched_does_not_hold_the_others_up()
    {
        _bench.Source.Files["other-file"] = [42];
        _bench.Queue(Contract());
        _bench.Outbox.Append(Other, Sample.December, Sample.Document(7, "Акт.pdf", 1, "other-file"), _bench.Workspace.Clock.Now);
        _bench.Outbox.Flush();
        await _bench.DeliverAsync();
        _bench.Archive.Refused = $"{Sample.Folder.Value}/Документи";

        await Assert.ThrowsAsync<IOException>(_bench.FetchAsync);

        string other = Path.Combine(_bench.Workspace.ArchiveRoot, Other.Value, "Документи", "2026-12", "Акт (7).pdf");
        Assert.Equal([42], await File.ReadAllBytesAsync(other, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Every_file_of_a_list_is_fetched_in_the_order_of_its_lines()
    {
        _bench.Source.Files["second"] = [8, 8];

        await _bench.ArchiveAsync(Contract(), Sample.Document(6, "Акт.pdf", 2, "second"));

        Assert.Equal(["file-id", "second"], _bench.Source.Asked);
        Assert.Equal([$"saved {Place}", "saved Документи/2026-12/Акт (6).pdf"], _bench.Outcomes());
    }

    [Fact]
    public async Task File_that_keeps_a_list_waiting_does_not_make_the_others_be_reported_again()
    {
        _bench.Source.Refusal = "400: gone";
        _bench.Queue(Contract(), Sample.Document(6, "Акт.pdf", 2, "second"));
        await _bench.DeliverAsync();
        _bench.Archive.Refused = "Акт";
        await Assert.ThrowsAsync<IOException>(_bench.FetchAsync);
        await Assert.ThrowsAsync<IOException>(_bench.FetchAsync);
        await Assert.ThrowsAsync<IOException>(_bench.FetchAsync);
        Assert.Equal([$"failed {Place}"], _bench.Outcomes());
        Assert.Single(_bench.Workspace.Notifier.Sent);

        _bench.Archive.Refused = null;
        await _bench.FetchAsync();

        Assert.Equal([$"failed {Place}", "failed Документи/2026-12/Акт (6).pdf"], _bench.Outcomes());
        Assert.Equal(["0000000001.2026-12.sent"], _bench.Workspace.QueueFiles());
    }

    [Fact]
    public async Task Line_repeated_in_a_list_gives_one_file_and_one_outcome()
    {
        await _bench.ArchiveAsync(Contract(), Contract());

        Assert.Equal(["file-id"], _bench.Source.Asked);
        Assert.Equal([$"saved {Place}"], _bench.Outcomes());
    }

    [Fact]
    public async Task Notice_that_cannot_be_sent_stops_nothing()
    {
        _bench.Source.Refusal = "400: gone";
        _bench.Workspace.Notifier.IsDown = true;

        await _bench.ArchiveAsync(Contract());

        Assert.Equal([$"failed {Place}"], _bench.Outcomes());
        Assert.Equal(["0000000001.2026-12.sent"], _bench.Workspace.QueueFiles());
    }

    [Fact]
    public async Task Notice_that_could_not_be_sent_is_sent_once_by_a_later_pass()
    {
        _bench.Source.Refusal = "400: gone";
        _bench.Workspace.Notifier.IsDown = true;
        await _bench.ArchiveAsync(Contract());

        _bench.Workspace.Notifier.IsDown = false;
        await _bench.FetchAsync();
        await _bench.FetchAsync();

        Assert.Contains("gone", Assert.Single(_bench.Workspace.Notifier.Sent), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Notice_no_administrator_received_is_sent_again()
    {
        _bench.Source.Refusal = "400: gone";
        _bench.Workspace.Notifier.ReachesNobody = true;
        await _bench.ArchiveAsync(Contract());

        _bench.Workspace.Notifier.ReachesNobody = false;
        await _bench.FetchAsync();

        Assert.Single(_bench.Workspace.Notifier.Sent);
    }

    [Fact]
    public async Task Nothing_is_left_in_the_folder_of_temporary_files()
    {
        await _bench.ArchiveAsync(Contract());

        Assert.Empty(Directory.EnumerateFiles(_bench.Workspace.Layout.TemporaryRoot));
    }

    private async Task FailEveryHalfHourAsync(TimeSpan duration)
    {
        for (TimeSpan passed = TimeSpan.Zero; passed < duration; passed += TimeSpan.FromMinutes(30))
        {
            await Assert.ThrowsAsync<IOException>(_bench.FetchAsync);
            _bench.Workspace.Clock.Now += TimeSpan.FromMinutes(30);
        }

        _bench.Workspace.Clock.Now -= TimeSpan.FromMinutes(30);
    }

    private static ArchiveEntry Contract() => Sample.Document(5, "Договір.pdf", Content.Length);

    private void Put(string place, byte[] content)
    {
        string path = _bench.Archived(place);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
    }
}
