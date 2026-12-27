using ChatArchiverBot.Domain.Archive;
using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Application.Archiving;

/// <summary>
/// Where the bot puts what it received until it is delivered: one queue per chat, on disk. The
/// update path only appends. It never reads and never looks for repeats, because the time spent
/// on one entry is what the bot is measured by; every entry carries its key for whoever reads it.
/// </summary>
public interface IOutbox
{
    /// <summary>Adds the entry to the end of the queue of its chat. Not yet safe from a power failure.</summary>
    void Append(FolderName folder, ArchiveMonth month, ArchiveEntry entry, DateTimeOffset receivedAt);

    /// <summary>Returns when everything appended so far survives a power failure.</summary>
    void Flush();

    /// <summary>
    /// After a failed write: lets go of the files in use, so that the next entry starts a new one.
    /// What was written stays queued, and the batch that failed arrives again and is queued again.
    /// </summary>
    void Discard();
}
