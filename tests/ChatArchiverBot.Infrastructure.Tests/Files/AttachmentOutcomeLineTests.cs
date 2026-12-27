using System.Text;
using System.Text.Json;
using ChatArchiverBot.Infrastructure.Files;
using ChatArchiverBot.Infrastructure.Tests.Support;

namespace ChatArchiverBot.Infrastructure.Tests.Files;

public class AttachmentOutcomeLineTests
{
    private const string Place = "Документи/2026-12/Договір (5).pdf";

    [Fact]
    public void Line_says_which_entry_where_the_file_is_and_how_it_ended()
    {
        byte[] line = AttachmentOutcomeLine.Write(Sample.Document(5, "Договір.pdf", 7), Place, "saved", 7, null, Sample.At(14, 12, 0));

        using var read = JsonDocument.Parse(line);
        Assert.Equal(1, read.RootElement.GetProperty("v").GetInt32());
        Assert.Equal("m:-1001234:5", read.RootElement.GetProperty("key").GetString());
        Assert.Equal(-1001234, read.RootElement.GetProperty("chat_id").GetInt64());
        Assert.Equal(5, read.RootElement.GetProperty("msg_id").GetInt64());
        Assert.Equal(Place, read.RootElement.GetProperty("path").GetString());
        Assert.Equal("saved", read.RootElement.GetProperty("status").GetString());
        Assert.Equal(7, read.RootElement.GetProperty("size").GetInt64());
        Assert.Equal(Sample.At(14, 12, 0), read.RootElement.GetProperty("at").GetDateTimeOffset());
        Assert.False(read.RootElement.TryGetProperty("reason", out _));
    }

    [Fact]
    public void Line_of_a_file_that_is_not_there_gives_the_reason_and_no_size()
    {
        byte[] line = AttachmentOutcomeLine.Write(Sample.Document(5, "Договір.pdf", 7), Place, "failed", null, "400: gone", Sample.At(14, 12, 0));

        using var read = JsonDocument.Parse(line);
        Assert.Equal("400: gone", read.RootElement.GetProperty("reason").GetString());
        Assert.False(read.RootElement.TryGetProperty("size", out _));
    }

    [Fact]
    public void Line_is_one_line_with_cyrillic_as_it_is()
    {
        string line = Encoding.UTF8.GetString(AttachmentOutcomeLine.Write(Sample.Document(5, "Договір.pdf", 7), Place, "saved", 7, null, Sample.At(14, 12, 0)));

        Assert.Contains("Документи/2026-12/Договір (5).pdf", line, StringComparison.Ordinal);
        Assert.EndsWith("\n", line, StringComparison.Ordinal);
        Assert.Equal(1, line.Count(character => character == '\n'));
    }
}
