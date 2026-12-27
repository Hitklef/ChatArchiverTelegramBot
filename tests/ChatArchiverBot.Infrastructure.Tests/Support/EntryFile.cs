using ChatArchiverBot.Domain.Archive;
using ChatArchiverBot.Infrastructure.Files;

namespace ChatArchiverBot.Infrastructure.Tests.Support;

/// <summary>A jsonl file read the way a reader of the archive reads it: line by line, skipping what is not an entry.</summary>
internal static class EntryFile
{
    public static IReadOnlyList<ArchiveEntry> Read(string path) =>
        File.Exists(path)
            ? [.. JsonLines.Split(Bytes(path)).Select(EntryLineReader.TryRead).OfType<StoredEntry>().Select(stored => stored.Entry)]
            : [];

    /// <summary>Also of a file the bot still has open for writing.</summary>
    private static byte[] Bytes(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var content = new MemoryStream();
        stream.CopyTo(content);
        return content.ToArray();
    }
}
