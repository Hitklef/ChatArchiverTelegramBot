namespace ChatArchiverBot.Infrastructure.Files;

/// <summary>Cuts the content of a jsonl file into its lines.</summary>
public static class JsonLines
{
    private const byte LineEnd = (byte)'\n';

    /// <summary>Empty lines are left out; what follows the last line end is a line too.</summary>
    public static IReadOnlyList<ReadOnlyMemory<byte>> Split(ReadOnlyMemory<byte> content)
    {
        var lines = new List<ReadOnlyMemory<byte>>();
        while (!content.IsEmpty)
        {
            int end = content.Span.IndexOf(LineEnd);
            ReadOnlyMemory<byte> line = end < 0 ? content : content[..end];
            content = end < 0 ? ReadOnlyMemory<byte>.Empty : content[(end + 1)..];
            if (!line.IsEmpty)
            {
                lines.Add(line);
            }
        }

        return lines;
    }
}
