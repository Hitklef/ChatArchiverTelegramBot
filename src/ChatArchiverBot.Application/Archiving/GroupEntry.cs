using ChatArchiverBot.Domain.Archive;

namespace ChatArchiverBot.Application.Archiving;

/// <summary>A message, an edit or a service message of a group.</summary>
public sealed record GroupEntry(string ChatTitle, ArchiveEntry Entry) : IncomingUpdate;
