using ChatArchiverBot.Domain.Archive;
using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Infrastructure.Database;

/// <summary>One message as the database keeps it: where it belongs, what it is, and the line it came as.</summary>
public sealed record MessageRow(FolderName Folder, ArchiveMonth Month, ArchiveEntry Entry, DateTimeOffset ReceivedAt, string Line);
