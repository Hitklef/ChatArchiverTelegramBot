namespace ChatArchiverBot.Infrastructure.Remote;

/// <summary>
/// How to reach the archive over SFTP. <see cref="HostKeyFingerprint"/> is the SHA-256 fingerprint
/// of the key of the host as <c>ssh-keygen -lf</c> prints it; a host with another key is refused.
/// The account signs in with the private key when a file is named, otherwise with the password.
/// </summary>
public sealed record SftpSettings(
    string Host,
    int Port,
    string User,
    string Password,
    string PrivateKeyFile,
    string HostKeyFingerprint,
    string Root);
