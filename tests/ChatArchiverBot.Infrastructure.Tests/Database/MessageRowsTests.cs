using System.Text;
using ChatArchiverBot.Infrastructure.Database;
using ChatArchiverBot.Infrastructure.Files;
using ChatArchiverBot.Infrastructure.Outbox;
using ChatArchiverBot.Infrastructure.Tests.Support;

namespace ChatArchiverBot.Infrastructure.Tests.Database;

public class MessageRowsTests
{
    private static readonly OutboxSegment Segment = new(Sample.Folder, Sample.December, 1, "unused");

    [Fact]
    public void Every_readable_line_is_a_row_with_the_line_it_came_as()
    {
        byte[] first = EntryLineWriter.Write(Sample.Text(1, Sample.At(14, 9, 0), Sample.Ivan, "раз"), Sample.At(14, 12, 0));
        byte[] second = EntryLineWriter.Write(Sample.Text(2, Sample.At(14, 9, 1), Sample.Olena, "два"), Sample.At(14, 12, 0));

        IReadOnlyList<MessageRow> rows = DatabaseCopier.RowsOf(Segment, (byte[])[.. first, .. second], out int unreadable);

        Assert.Equal(0, unreadable);
        Assert.Equal(["m:-1001234:1", "m:-1001234:2"], rows.Select(row => row.Entry.Key.Value));
        Assert.Equal(Encoding.UTF8.GetString(first).TrimEnd('\n'), rows[0].Line);
        Assert.All(rows, row => Assert.Equal((Sample.Folder, Sample.December, Sample.At(14, 12, 0)), (row.Folder, row.Month, row.ReceivedAt)));
    }

    [Fact]
    public void Broken_and_empty_lines_give_no_row_and_do_not_stop_the_rest()
    {
        byte[] good = EntryLineWriter.Write(Sample.Text(1, Sample.At(14, 9, 0), Sample.Ivan, "раз"), Sample.At(14, 12, 0));
        byte[] content = [.. "\n{\"v\":1,\"event\":\"mess\n"u8, .. good, .. "\n\nне рядок\n"u8, .. good];

        IReadOnlyList<MessageRow> rows = DatabaseCopier.RowsOf(Segment, content, out int unreadable);

        Assert.Equal(2, unreadable);
        Assert.Equal(2, rows.Count);
    }
}
