using ChatArchiverBot.Application.Archiving;
using Renci.SshNet;
using Renci.SshNet.Common;
using Renci.SshNet.Sftp;

namespace ChatArchiverBot.Infrastructure.Remote;

/// <summary>
/// The archive in a remote folder, reached over SFTP with one connection that is opened when
/// needed and thrown away after any failure. One request at a time: the queues are small and
/// their order matters.
/// </summary>
public sealed class SftpArchive : IRemoteArchive, IDisposable
{
    private const string FingerprintPrefix = "SHA256:";

    /// <summary>A request that hangs must end by itself: every chat waits behind it.</summary>
    private static readonly TimeSpan AnswerWait = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan KeepAlive = TimeSpan.FromSeconds(30);

    private readonly SftpSettings _settings;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly HashSet<string> _knownFolders = new(StringComparer.Ordinal);
    private SftpClient? _client;

    public SftpArchive(SftpSettings settings)
    {
        _settings = settings;
    }

    public Task AppendAsync(string relativePath, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        return GuardedAsync(
            async client =>
            {
                string path = PathOf(relativePath);
                await EnsureFolderAsync(client, path[..path.LastIndexOf('/')], cancellationToken);
                await using SftpFileStream stream = await client.OpenAsync(path, FileMode.Append, FileAccess.Write, cancellationToken);
                await stream.WriteAsync(content, cancellationToken);
                await stream.FlushAsync(cancellationToken);
                return true;
            },
            cancellationToken);
    }

    public Task<long?> SizeAsync(string relativePath, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        return GuardedAsync(
            async client => await client.ExistsAsync(PathOf(relativePath), cancellationToken)
                ? (await client.GetAttributesAsync(PathOf(relativePath), cancellationToken)).Size
                : (long?)null,
            cancellationToken);
    }

    public Task WriteAsync(string relativePath, Stream content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        ArgumentNullException.ThrowIfNull(content);
        return GuardedAsync(
            async client =>
            {
                string path = PathOf(relativePath);
                await EnsureFolderAsync(client, path[..path.LastIndexOf('/')], cancellationToken);

                // Create also empties a file of that name: what an interrupted run left is written over from the start.
                await using SftpFileStream stream = await client.OpenAsync(path, FileMode.Create, FileAccess.Write, cancellationToken);
                await content.CopyToAsync(stream, cancellationToken);
                await stream.FlushAsync(cancellationToken);
                return true;
            },
            cancellationToken);
    }

    public void Dispose()
    {
        Disconnect();
        _gate.Dispose();
    }

    private string PathOf(string relativePath) => $"{_settings.Root.TrimEnd('/')}/{relativePath}";

    /// <summary>One request at a time, on a connection that is thrown away after any failure.</summary>
    private async Task<T> GuardedAsync<T>(Func<SftpClient, Task<T>> request, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return await request(await ConnectedAsync(cancellationToken));
        }
        catch
        {
            // What state the connection is in is unknown; the next request starts a new one.
            Disconnect();
            throw;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<SftpClient> ConnectedAsync(CancellationToken cancellationToken)
    {
        if (_client is { IsConnected: true } connected)
        {
            return connected;
        }

        Disconnect();
        var client = new SftpClient(new ConnectionInfo(_settings.Host, _settings.Port, _settings.User, SignIn()) { Timeout = AnswerWait })
        {
            OperationTimeout = AnswerWait,

            // A connection that died while nothing was sent is found dead before the next request, not by it.
            KeepAliveInterval = KeepAlive,
        };
        client.HostKeyReceived += CheckHostKey;
        _client = client;
        await client.ConnectAsync(cancellationToken);
        return client;
    }

    private AuthenticationMethod SignIn() =>
        _settings.PrivateKeyFile.Length > 0
            ? new PrivateKeyAuthenticationMethod(_settings.User, new PrivateKeyFile(_settings.PrivateKeyFile))
            : new PasswordAuthenticationMethod(_settings.User, _settings.Password);

    /// <summary>Only the host whose key was written down by the owner is the archive; anything else is somebody in between.</summary>
    private void CheckHostKey(object? sender, HostKeyEventArgs received)
    {
        string expected = _settings.HostKeyFingerprint.Trim();
        string bare = expected.StartsWith(FingerprintPrefix, StringComparison.Ordinal) ? expected[FingerprintPrefix.Length..] : expected;
        received.CanTrust = string.Equals(received.FingerPrintSHA256, bare.TrimEnd('='), StringComparison.Ordinal);
    }

    /// <summary>Creates the folder and the folders above it, below the root, once per connection.</summary>
    private async Task EnsureFolderAsync(SftpClient client, string folder, CancellationToken cancellationToken)
    {
        if (_knownFolders.Contains(folder))
        {
            return;
        }

        string root = _settings.Root.TrimEnd('/');
        string current = root;
        foreach (string part in folder[root.Length..].Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            current = $"{current}/{part}";
            if (!await client.ExistsAsync(current, cancellationToken))
            {
                await client.CreateDirectoryAsync(current, cancellationToken);
            }
        }

        _knownFolders.Add(folder);
    }

    private void Disconnect()
    {
        _knownFolders.Clear();
        _client?.Dispose();
        _client = null;
    }
}
