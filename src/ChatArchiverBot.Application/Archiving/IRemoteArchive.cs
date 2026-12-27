namespace ChatArchiverBot.Application.Archiving;

/// <summary>
/// The archive the bot delivers to: a folder per chat, month files that only grow, and the files of
/// the messages. The bot never reads what it delivered; it only asks how big a file is.
/// Every <c>relativePath</c> uses forward slashes.
/// </summary>
public interface IRemoteArchive
{
    /// <summary>Adds the bytes to the end of the file, creating the file and its folders when they are missing.</summary>
    Task AppendAsync(string relativePath, ReadOnlyMemory<byte> content, CancellationToken cancellationToken);

    /// <summary>The size of the file, or null when there is no such file.</summary>
    Task<long?> SizeAsync(string relativePath, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the file from its first byte, creating its folders when they are missing. A file of
    /// that name is written over: the archive cannot rename, so the name is final from the start.
    /// </summary>
    Task WriteAsync(string relativePath, Stream content, CancellationToken cancellationToken);
}
