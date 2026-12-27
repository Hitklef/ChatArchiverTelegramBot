namespace ChatArchiverBot.Application.Archiving;

/// <summary>
/// The settings the update path needs, already turned into domain objects. The zone decides
/// which month an entry belongs to: the files on the archive are cut at midnight there.
/// </summary>
public sealed record ArchivingRules(int FolderNameLimit, TimeZoneInfo Zone);
