using ChatArchiverBot.Application.Archiving;

namespace ChatArchiverBot.Infrastructure.Outbox;

/// <summary>
/// Adds whole lines to the files of the archive. An append that failed half way, or one cut by a
/// crash, may have left a piece of a line at the end of the file, and the next line would grow
/// onto it. So whenever the end of the file is not known to be a line end, the lines are sent
/// with a line end in front: at worst an empty line, which no reader minds.
/// </summary>
internal sealed class LineAppender
{
    private const byte LineEnd = (byte)'\n';

    private readonly IRemoteArchive _archive;

    /// <summary>The files this run has added to without a failure since: their last byte is known to end a line.</summary>
    private readonly HashSet<string> _endsWithLine = new(StringComparer.Ordinal);

    public LineAppender(IRemoteArchive archive)
    {
        _archive = archive;
    }

    public async Task AppendAsync(string path, byte[] lines, CancellationToken cancellationToken)
    {
        bool endsWithLine = _endsWithLine.Remove(path);
        await _archive.AppendAsync(path, endsWithLine ? lines : [LineEnd, .. lines], cancellationToken);
        _endsWithLine.Add(path);
    }
}
