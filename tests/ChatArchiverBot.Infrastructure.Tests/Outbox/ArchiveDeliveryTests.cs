using ChatArchiverBot.Domain.Archive;
using ChatArchiverBot.Domain.Chats;
using ChatArchiverBot.Infrastructure.Tests.Support;

namespace ChatArchiverBot.Infrastructure.Tests.Outbox;

public sealed class ArchiveDeliveryTests : IDisposable
{
    private static readonly FolderName Other = FolderName.From("Склад", 140);
    private readonly QueueBench _bench = new();

    public void Dispose() => _bench.Dispose();

    [Fact]
    public async Task Queue_is_added_to_the_month_file_in_order_and_waits_for_the_database()
    {
        _bench.Queue(Message(1), Message(2));
        await _bench.DeliverAsync();
        _bench.Queue(Message(3));

        await _bench.DeliverAsync();

        Assert.Equal([1L, 2L, 3L], _bench.Delivered());
        Assert.Equal(["0000000001.2026-12.sent", "0000000002.2026-12.sent"], _bench.Workspace.QueueFiles());
        Assert.NotNull(_bench.Signals.Database.PendingSince);
    }

    [Fact]
    public async Task Every_month_has_a_file_of_its_own()
    {
        _bench.Queue(Message(1, month: 11), Message(2));

        await _bench.DeliverAsync();

        Assert.Equal([1L], _bench.Delivered(Path.Combine(_bench.Workspace.ArchiveRoot, Sample.Folder.Value, "messages", "2026-11.jsonl")));
        Assert.Equal([2L], _bench.Delivered());
    }

    [Fact]
    public async Task Nothing_queued_sends_nothing()
    {
        await _bench.DeliverAsync();

        Assert.Empty(_bench.Archive.Appends);
    }

    [Fact]
    public async Task Archive_out_of_reach_keeps_the_queue_and_the_next_pass_delivers_it_in_order()
    {
        _bench.Queue(Message(1));
        _bench.Archive.Refused = Sample.Folder.Value;
        await Assert.ThrowsAsync<IOException>(_bench.DeliverAsync);
        _bench.Queue(Message(2));
        await Assert.ThrowsAsync<IOException>(_bench.DeliverAsync);
        Assert.Equal(["0000000001.2026-12.jsonl", "0000000002.2026-12.jsonl"], _bench.Workspace.QueueFiles());

        _bench.Archive.Refused = null;
        await _bench.DeliverAsync();

        Assert.Equal([1L, 2L], _bench.Delivered());
    }

    [Fact]
    public async Task Chat_that_cannot_be_delivered_does_not_hold_the_others_up()
    {
        _bench.Queue(Message(1));
        _bench.Outbox.Append(Other, Sample.December, Message(7), _bench.Workspace.Clock.Now);
        _bench.Outbox.Flush();
        _bench.Archive.Refused = Sample.Folder.Value;

        await Assert.ThrowsAsync<IOException>(_bench.DeliverAsync);

        Assert.Equal([7L], _bench.Delivered(Path.Combine(_bench.Workspace.ArchiveRoot, Other.Value, "messages", "2026-12.jsonl")));
        Assert.Empty(_bench.Delivered());
    }

    [Fact]
    public async Task Append_cut_half_way_repeats_the_lines_and_merges_none()
    {
        _bench.Queue(Message(1));
        await _bench.DeliverAsync();
        _bench.Queue(Message(2), Message(3));
        _bench.Archive.CutAfter = 40;
        await Assert.ThrowsAsync<IOException>(_bench.DeliverAsync);

        await _bench.DeliverAsync();

        Assert.Equal([1L, 2L, 3L], _bench.Delivered());
    }

    [Fact]
    public async Task Crash_between_the_append_and_the_mark_repeats_the_piece_and_loses_nothing()
    {
        _bench.Queue(Message(1), Message(2));
        await _bench.DeliverAsync();
        string sent = Path.Combine(_bench.Workspace.QueueFolder, "0000000001.2026-12.sent");
        File.Move(sent, Path.ChangeExtension(sent, ".jsonl"));
        _bench.Restart();
        _bench.Queue(Message(3));

        await _bench.DeliverAsync();

        Assert.Equal([1L, 2L, 1L, 2L, 3L], _bench.Delivered());
    }

    [Fact]
    public async Task File_left_with_a_torn_end_by_an_earlier_run_gets_its_next_lines_whole()
    {
        _bench.Queue(Message(1));
        await _bench.DeliverAsync();
        await File.AppendAllTextAsync(_bench.Workspace.MessagesFile, "{\"v\":1,\"key\":\"m:", TestContext.Current.CancellationToken);
        _bench.Restart();
        _bench.Queue(Message(2));

        await _bench.DeliverAsync();

        Assert.Equal([1L, 2L], _bench.Delivered());
    }

    private static ArchiveEntry Message(long id, int month = 12) => Sample.Text(id, Sample.At(14, 9, 0, month), Sample.Ivan, "текст");
}
