namespace ChatArchiverBot.Domain.Archive;

/// <summary>What Telegram tells about an attached file. The file itself is fetched after the entry is written.</summary>
public sealed record AttachedFile(string? OriginalName, string? MimeType, long? Size, string UniqueId, string FileId)
{
    /// <summary>Where the file lies in the folder of its chat, forward slashes. Null when the file is not fetched.</summary>
    public string? Path { get; init; }
}
