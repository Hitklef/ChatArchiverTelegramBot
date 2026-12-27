namespace ChatArchiverBot.Application.Archiving;

/// <summary>Where the files of messages come from.</summary>
public interface IAttachmentSource
{
    /// <summary>
    /// Copies the file into <paramref name="destination"/>. Returns null when it is copied, and the
    /// reason when the file will never be given, so asking again is of no use. Anything that may
    /// pass, such as a network failure, is thrown.
    /// </summary>
    Task<string?> DownloadAsync(string fileId, Stream destination, CancellationToken cancellationToken);
}
