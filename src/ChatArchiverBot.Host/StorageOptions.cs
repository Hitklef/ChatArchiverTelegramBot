namespace ChatArchiverBot.Host;

/// <summary>
/// Where the queues are delivered. Either <see cref="Folder"/>, a folder of this machine, or
/// <see cref="Host"/> with the rest: a remote folder over SFTP. Exactly one of the two.
/// </summary>
public sealed class StorageOptions
{
    public string Folder { get; set; } = string.Empty;

    public string Host { get; set; } = string.Empty;

    public int Port { get; set; } = 22;

    public string User { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    public string PrivateKeyFile { get; set; } = string.Empty;

    /// <summary>As <c>ssh-keygen -lf</c> prints it: <c>SHA256:...</c>. A host with another key is refused.</summary>
    public string HostKeyFingerprint { get; set; } = string.Empty;

    /// <summary>
    /// The folder of the archive as the SFTP account sees it. It has to exist: only the folders
    /// below it are created.
    /// </summary>
    public string Root { get; set; } = string.Empty;
}
