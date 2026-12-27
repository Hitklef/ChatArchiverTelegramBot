using ChatArchiverBot.Domain.Archive;
using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Infrastructure.Outbox;

/// <summary>A closed piece of the queue of one chat: lines of one month, in the order they were received.</summary>
public sealed record OutboxSegment(FolderName Folder, ArchiveMonth Month, long Sequence, string Path);
