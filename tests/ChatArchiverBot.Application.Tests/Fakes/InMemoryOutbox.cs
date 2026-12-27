using ChatArchiverBot.Application.Archiving;
using ChatArchiverBot.Domain.Archive;
using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Application.Tests.Fakes;

/// <summary>The queues kept in memory: what was appended, per chat and month, in the order it came.</summary>
internal sealed class InMemoryOutbox : IOutbox
{
    public Dictionary<string, List<ArchiveEntry>> Files { get; } = [];

    public int FailingAppends { get; set; }

    public int Flushes { get; private set; }

    public int Discards { get; private set; }

    public IEnumerable<ArchiveEntry> All => Files.Values.SelectMany(entries => entries);

    public void Append(FolderName folder, ArchiveMonth month, ArchiveEntry entry, DateTimeOffset receivedAt)
    {
        if (FailingAppends > 0)
        {
            FailingAppends--;
            throw new IOException("disk full");
        }

        string name = $"{folder.Value}/{month}";
        if (!Files.TryGetValue(name, out List<ArchiveEntry>? entries))
        {
            entries = [];
            Files[name] = entries;
        }

        entries.Add(entry);
    }

    public void Flush() => Flushes++;

    public void Discard() => Discards++;

    public IReadOnlyList<ArchiveEntry> File(string folder, string month) =>
        Files.GetValueOrDefault($"{folder}/{month}", []);
}
