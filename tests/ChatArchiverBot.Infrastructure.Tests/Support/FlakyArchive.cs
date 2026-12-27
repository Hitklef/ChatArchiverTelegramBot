using ChatArchiverBot.Application.Archiving;

namespace ChatArchiverBot.Infrastructure.Tests.Support;

/// <summary>An archive that fails when told to: before writing anything, or after writing a part.</summary>
internal sealed class FlakyArchive : IRemoteArchive
{
    private readonly IRemoteArchive _inner;

    public FlakyArchive(IRemoteArchive inner)
    {
        _inner = inner;
    }

    /// <summary>Requests for a path that contains this fail before anything is written.</summary>
    public string? Refused { get; set; }

    /// <summary>The next append writes only this many bytes and then fails.</summary>
    public int? CutAfter { get; set; }

    public List<string> Appends { get; } = [];

    /// <summary>The files written whole, in order.</summary>
    public List<string> Writes { get; } = [];

    public async Task AppendAsync(string relativePath, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        Refuse(relativePath);
        if (CutAfter is { } cut)
        {
            CutAfter = null;
            await _inner.AppendAsync(relativePath, content[..cut], cancellationToken);
            throw new IOException("connection lost half way");
        }

        await _inner.AppendAsync(relativePath, content, cancellationToken);
        Appends.Add(relativePath);
    }

    public Task<long?> SizeAsync(string relativePath, CancellationToken cancellationToken)
    {
        Refuse(relativePath);
        return _inner.SizeAsync(relativePath, cancellationToken);
    }

    public async Task WriteAsync(string relativePath, Stream content, CancellationToken cancellationToken)
    {
        Refuse(relativePath);
        await _inner.WriteAsync(relativePath, content, cancellationToken);
        Writes.Add(relativePath);
    }

    private void Refuse(string relativePath)
    {
        if (Refused is { } refused && relativePath.Contains(refused, StringComparison.Ordinal))
        {
            throw new IOException("connection lost");
        }
    }
}
