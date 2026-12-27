using ChatArchiverBot.Domain.Archive;

namespace ChatArchiverBot.Infrastructure.Files;

/// <summary>An entry as it lies in a jsonl line, with the moment the bot wrote it.</summary>
public sealed record StoredEntry(ArchiveEntry Entry, DateTimeOffset SavedAt);
