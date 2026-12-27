using System.Text;
using ChatArchiverBot.Domain.Archive;
using ChatArchiverBot.Infrastructure.Outbox;
using ChatArchiverBot.Infrastructure.Tests.Support;

namespace ChatArchiverBot.Infrastructure.Tests.Outbox;

public sealed class FileOutboxTests : IDisposable
{
    private readonly QueueBench _bench = new();

    public void Dispose() => _bench.Dispose();

    [Fact]
    public void Appended_lines_are_in_one_open_piece_readable_before_it_is_closed()
    {
        _bench.Queue(Message(1), Message(2));

        string name = Assert.Single(_bench.Workspace.QueueFiles());
        Assert.Equal("0000000001.2026-12.open", name);
        Assert.Equal([1L, 2L], Ids(Path.Combine(_bench.Workspace.QueueFolder, name)));
    }

    [Fact]
    public void Closing_hands_over_the_piece_and_the_next_entry_starts_another()
    {
        _bench.Queue(Message(1));

        OutboxSegment closed = Assert.Single(_bench.Outbox.Close(Sample.Folder));
        _bench.Queue(Message(2));

        Assert.Equal((Sample.Folder, Sample.December, 1L), (closed.Folder, closed.Month, closed.Sequence));
        Assert.Equal(["0000000001.2026-12.jsonl", "0000000002.2026-12.open"], _bench.Workspace.QueueFiles());
    }

    [Fact]
    public void Entries_of_another_month_go_to_a_piece_of_their_own_and_keep_the_order()
    {
        _bench.Queue(Message(1, month: 11), Message(2), Message(3, month: 11));

        IReadOnlyList<OutboxSegment> closed = _bench.Outbox.Close(Sample.Folder);

        Assert.Equal(["2026-11", "2026-12", "2026-11"], closed.Select(segment => segment.Month.ToString()));
        Assert.Equal([1L, 2L, 3L], closed.SelectMany(segment => Ids(segment.Path)));
    }

    [Fact]
    public void Piece_that_grew_big_enough_is_closed_and_the_next_entry_starts_another()
    {
        using var small = new FileOutbox(_bench.Workspace.Layout, segmentBytes: 300);
        for (int id = 1; id <= 6; id++)
        {
            small.Append(Sample.Folder, Sample.December, Message(id), _bench.Workspace.Clock.Now);
        }

        small.Flush();
        IReadOnlyList<OutboxSegment> closed = small.Close(Sample.Folder);

        Assert.True(closed.Count > 1);
        Assert.All(closed, segment => Assert.InRange(new FileInfo(segment.Path).Length, 1, 900));
        Assert.Equal([1L, 2L, 3L, 4L, 5L, 6L], closed.SelectMany(segment => Ids(segment.Path)));
    }

    [Fact]
    public void Piece_of_an_earlier_month_is_closed_as_soon_as_the_month_changes()
    {
        _bench.Queue(Message(1, month: 11), Message(2));

        Assert.Equal(["0000000001.2026-11.jsonl", "0000000002.2026-12.open"], _bench.Workspace.QueueFiles());
    }

    [Fact]
    public void Closing_an_empty_queue_gives_nothing()
    {
        Assert.Empty(_bench.Outbox.Close(Sample.Folder));
        Assert.Empty(_bench.Outbox.Folders());
    }

    [Fact]
    public void Piece_left_open_by_a_crash_is_delivered_after_the_restart_before_new_entries()
    {
        _bench.Queue(Message(1));
        _bench.Restart();
        _bench.Queue(Message(2));

        IReadOnlyList<OutboxSegment> closed = _bench.Outbox.Close(Sample.Folder);

        Assert.Equal([1L, 2L], closed.Select(segment => segment.Sequence));
        Assert.Equal([1L, 2L], closed.SelectMany(segment => Ids(segment.Path)));
    }

    [Fact]
    public void Line_cut_by_a_crash_does_not_swallow_anything()
    {
        _bench.Queue(Message(1));
        _bench.Restart();
        string left = Path.Combine(_bench.Workspace.QueueFolder, "0000000001.2026-12.open");
        File.AppendAllText(left, "{\"v\":1,\"event\":\"mess");

        OutboxSegment closed = Assert.Single(_bench.Outbox.Close(Sample.Folder));

        Assert.EndsWith("\n", Encoding.UTF8.GetString(File.ReadAllBytes(closed.Path)), StringComparison.Ordinal);
        Assert.Equal([1L], Ids(closed.Path));
    }

    [Fact]
    public void Failed_batch_keeps_what_it_queued()
    {
        _bench.Write(Message(1));
        _bench.Outbox.Discard();
        _bench.Queue(Message(1), Message(2));

        Assert.Equal([1L, 1L, 2L], _bench.Outbox.Close(Sample.Folder).SelectMany(segment => Ids(segment.Path)));
    }

    [Fact]
    public void Sent_piece_waits_for_the_database_and_is_gone_once_removed()
    {
        _bench.Queue(Message(1));
        OutboxSegment closed = Assert.Single(_bench.Outbox.Close(Sample.Folder));

        FileOutbox.MarkSent(closed);
        OutboxSegment sent = Assert.Single(_bench.Outbox.SentSegments(Sample.Folder));
        Assert.Empty(_bench.Outbox.Close(Sample.Folder));
        FileOutbox.Remove(sent);

        Assert.Empty(_bench.Workspace.QueueFiles());
    }

    [Fact]
    public void Numbers_are_not_given_out_twice_even_when_the_queue_was_emptied()
    {
        _bench.Queue(Message(1));
        FileOutbox.Remove(Assert.Single(_bench.Outbox.Close(Sample.Folder)));

        _bench.Queue(Message(2));

        Assert.Equal(["0000000002.2026-12.open"], _bench.Workspace.QueueFiles());
    }

    [Fact]
    public async Task Appending_while_the_queue_is_being_closed_loses_nothing_and_keeps_the_order()
    {
        const int Count = 2000;
        var collected = new List<long>();
        Task writing = Task.Run(() =>
        {
            for (int id = 1; id <= Count; id++)
            {
                _bench.Queue(Message(id));
            }
        }, TestContext.Current.CancellationToken);

        while (!writing.IsCompleted)
        {
            Collect(collected);
        }

        await writing;
        Collect(collected);

        Assert.Equal(Enumerable.Range(1, Count).Select(id => (long)id), collected);
    }

    private void Collect(List<long> collected)
    {
        foreach (OutboxSegment segment in _bench.Outbox.Close(Sample.Folder))
        {
            collected.AddRange(Ids(segment.Path));
            FileOutbox.Remove(segment);
        }
    }

    private static ArchiveEntry Message(long id, int month = 12) => Sample.Text(id, Sample.At(14, 9, 0, month), Sample.Ivan, "текст");

    private static long[] Ids(string path) => [.. EntryFile.Read(path).Select(entry => entry.MessageId!.Value.Value)];
}
