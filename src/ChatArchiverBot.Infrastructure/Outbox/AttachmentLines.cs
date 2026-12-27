using ChatArchiverBot.Domain.Archive;
using ChatArchiverBot.Infrastructure.Files;

namespace ChatArchiverBot.Infrastructure.Outbox;

/// <summary>Picks out of a piece of the queue the lines whose file has a place in the archive and is to be fetched.</summary>
internal static class AttachmentLines
{
    private const byte LineEnd = (byte)'\n';

    /// <summary>The lines, each with its line end; empty when the piece names no file.</summary>
    public static byte[] Of(ReadOnlyMemory<byte> piece)
    {
        // Most pieces are text only: they are not parsed a second time just to learn that.
        if (piece.Span.IndexOf("\"path\":"u8) < 0)
        {
            return [];
        }

        return [.. JsonLines.Split(piece).Where(line => FileOf(line) is not null).SelectMany(line => (byte[])[.. line.Span, LineEnd])];
    }

    /// <summary>The entry of the line when it names a file with a place in the archive.</summary>
    public static ArchiveEntry? FileOf(ReadOnlyMemory<byte> line) =>
        EntryLineReader.TryRead(line) is { Entry: { MessageId: not null, Content.File.Path: not null } entry } ? entry : null;
}
