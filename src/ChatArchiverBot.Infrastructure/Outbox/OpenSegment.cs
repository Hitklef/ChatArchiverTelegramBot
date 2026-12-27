using ChatArchiverBot.Domain.Archive;

namespace ChatArchiverBot.Infrastructure.Outbox;

/// <summary>The piece of a queue the bot is appending to right now.</summary>
internal sealed class OpenSegment
{
    public OpenSegment(ArchiveMonth month, string path, FileStream stream)
    {
        Month = month;
        Path = path;
        Stream = stream;
    }

    public ArchiveMonth Month { get; }

    public string Path { get; }

    public FileStream Stream { get; }

    /// <summary>Holds lines the disk has not confirmed yet.</summary>
    public bool IsDirty { get; set; }

    /// <summary>How much was appended: a piece is closed when it is big enough, so no reader ever holds more than that in memory.</summary>
    public long Bytes { get; set; }
}
