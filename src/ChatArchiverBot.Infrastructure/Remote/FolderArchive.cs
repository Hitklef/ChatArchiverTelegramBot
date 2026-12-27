using ChatArchiverBot.Application.Archiving;

namespace ChatArchiverBot.Infrastructure.Remote;

/// <summary>The archive as a folder of this machine: for development, for tests, and for a share that is mounted.</summary>
public sealed class FolderArchive : IRemoteArchive
{
    private readonly string _root;

    public FolderArchive(string root)
    {
        _root = root;
    }

    public async Task AppendAsync(string relativePath, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        await using FileStream stream = Open(relativePath, FileMode.Append);
        await stream.WriteAsync(content, cancellationToken);
        stream.Flush(flushToDisk: true);
    }

    public Task<long?> SizeAsync(string relativePath, CancellationToken cancellationToken)
    {
        var file = new FileInfo(PathOf(relativePath));
        return Task.FromResult(file.Exists ? file.Length : (long?)null);
    }

    public async Task WriteAsync(string relativePath, Stream content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        await using FileStream stream = Open(relativePath, FileMode.Create);
        await content.CopyToAsync(stream, cancellationToken);
        stream.Flush(flushToDisk: true);
    }

    private FileStream Open(string relativePath, FileMode mode)
    {
        string path = PathOf(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!); // A file of the archive always lies in the folder of a chat.
        return new FileStream(path, mode, FileAccess.Write, FileShare.Read | FileShare.Delete);
    }

    private string PathOf(string relativePath)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        return Path.Combine([_root, .. relativePath.Split('/')]);
    }
}
