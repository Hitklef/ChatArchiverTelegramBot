using System.Globalization;
using ChatArchiverBot.Application.Archiving;
using ChatArchiverBot.Domain.Archive;
using ChatArchiverBot.Domain.Chats;
using ChatArchiverBot.Infrastructure.Files;

namespace ChatArchiverBot.Infrastructure.Outbox;

/// <summary>
/// The queues on disk: a folder per chat, and in it pieces named
/// <c>sequence.month.state</c>. A piece is <c>open</c> while the bot appends to it, <c>jsonl</c>
/// once closed and waiting for the archive, <c>sent</c> once the archive has it and the database
/// does not yet, and then it is deleted. Beside a piece there may be a list named <c>files</c>: the lines
/// whose files are still to be fetched, deleted when all of them are in the archive. The sequence grows, so the order of the names is the
/// order of delivery.
/// </summary>
public sealed class FileOutbox : IOutbox, IDisposable
{
    private const string Open = ".open";
    private const string Closed = ".jsonl";
    private const string Sent = ".sent";
    private const string FileTasks = ".files";
    private const byte LineEnd = (byte)'\n';

    /// <summary>A piece that reached this size is closed and the next entry starts another one.</summary>
    private const long DefaultSegmentBytes = 4 * 1024 * 1024;

    private readonly Lock _gate = new();
    private readonly string _root;
    private readonly Dictionary<string, OpenSegment> _open = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> _sequences = new(StringComparer.Ordinal);
    private readonly HashSet<string> _unsyncedFolders = new(StringComparer.Ordinal);

    /// <summary>The chats whose folder holds no open piece other than the one in use: nothing there to look for.</summary>
    private readonly HashSet<string> _swept = new(StringComparer.Ordinal);
    private readonly long _segmentBytes;

    public FileOutbox(StateLayout layout)
        : this(layout, DefaultSegmentBytes)
    {
    }

    public FileOutbox(StateLayout layout, long segmentBytes)
    {
        ArgumentNullException.ThrowIfNull(layout);
        _root = layout.OutboxRoot;
        _segmentBytes = segmentBytes;
    }

    public void Append(FolderName folder, ArchiveMonth month, ArchiveEntry entry, DateTimeOffset receivedAt)
    {
        ArgumentNullException.ThrowIfNull(folder);
        byte[] line = EntryLineWriter.Write(entry, receivedAt);
        lock (_gate)
        {
            OpenSegment segment = SegmentFor(folder, month);
            segment.IsDirty = true;
            segment.Stream.Write(line);
            segment.Bytes += line.Length;
        }
    }

    public void Flush()
    {
        lock (_gate)
        {
            foreach (OpenSegment segment in _open.Values.Where(segment => segment.IsDirty))
            {
                segment.Stream.Flush(flushToDisk: true);
                segment.IsDirty = false;
            }

            foreach (string folder in _unsyncedFolders)
            {
                DirectorySync.Flush(folder);
            }

            _unsyncedFolders.Clear();
        }
    }

    /// <summary>The files stay as they are, still named open; the next closing of the chat's queue picks them up.</summary>
    public void Discard()
    {
        lock (_gate)
        {
            foreach (OpenSegment segment in _open.Values)
            {
                segment.Stream.Dispose();
            }

            _open.Clear();
            _swept.Clear();
        }
    }

    public void Dispose() => Discard();

    /// <summary>The chats that have a queue folder, with or without anything in it.</summary>
    public IReadOnlyList<FolderName> Folders() =>
        Directory.Exists(_root)
            ? [.. Directory.EnumerateDirectories(_root).Select(path => FolderName.Parse(Path.GetFileName(path))).OfType<FolderName>()]
            : [];

    /// <summary>
    /// Closes what the bot is appending to, and what an earlier run left open, and returns every
    /// piece that waits for the archive, oldest first. The next entry starts a new piece.
    /// </summary>
    public IReadOnlyList<OutboxSegment> Close(FolderName folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        lock (_gate)
        {
            if (_open.Remove(folder.Value, out OpenSegment? current))
            {
                Seal(current);
            }

            Sweep(folder);
        }

        return Segments(folder, Closed);
    }

    /// <summary>The pieces the archive has and the database does not, oldest first.</summary>
    public IReadOnlyList<OutboxSegment> SentSegments(FolderName folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        return Segments(folder, Sent);
    }

    /// <summary>
    /// Puts beside the piece the lines whose files are still to be fetched. Written whole and under its
    /// name in one step; writing it again for the same piece replaces it with the same lines.
    /// </summary>
    public static Task QueueFilesAsync(OutboxSegment segment, ReadOnlyMemory<byte> lines, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(segment);
        return AtomicFile.WriteAsync(Path.ChangeExtension(segment.Path, FileTasks), lines, cancellationToken);
    }

    /// <summary>
    /// The lists of files to fetch, oldest first. A list whose piece still waits for the archive is left out:
    /// that piece may be delivered again and write the list again, and a list already worked through would come back.
    /// </summary>
    public IReadOnlyList<OutboxSegment> PendingFiles(FolderName folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        return [.. Segments(folder, FileTasks).Where(list => !File.Exists(Path.ChangeExtension(list.Path, Closed)))];
    }

    public static void MarkSent(OutboxSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        File.Move(segment.Path, Path.ChangeExtension(segment.Path, Sent));
    }

    public static void Remove(OutboxSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        File.Delete(segment.Path);
    }

    /// <summary>
    /// Closes the pieces an earlier run, or a failed batch, left open. Looked for once, and again only after a
    /// failure: the folder is not listed under the lock every time the queue is emptied.
    /// </summary>
    private void Sweep(FolderName folder)
    {
        if (!_swept.Add(folder.Value))
        {
            return;
        }

        foreach (string path in Files(folder, Open))
        {
            EndLastLine(path);
            File.Move(path, Path.ChangeExtension(path, Closed));
        }
    }

    /// <summary>The piece is complete and on disk under the name the delivery looks for.</summary>
    private static void Seal(OpenSegment segment)
    {
        using (FileStream stream = segment.Stream)
        {
            stream.Flush(flushToDisk: true);
        }

        File.Move(segment.Path, Path.ChangeExtension(segment.Path, Closed));
    }

    /// <summary>
    /// A line cut short by a crash would swallow the line after it. With a line end it stays what
    /// it is: one broken line that every reader skips, while Telegram delivers its update again.
    /// </summary>
    private static void EndLastLine(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read | FileShare.Delete);
        if (stream.Length == 0)
        {
            return;
        }

        stream.Seek(-1, SeekOrigin.End);
        if (stream.ReadByte() != LineEnd)
        {
            stream.WriteByte(LineEnd);
            stream.Flush(flushToDisk: true);
        }
    }

    private OpenSegment SegmentFor(FolderName folder, ArchiveMonth month)
    {
        if (_open.TryGetValue(folder.Value, out OpenSegment? current) && current.Month == month && current.Bytes < _segmentBytes)
        {
            return current;
        }

        // A file holds lines of one month: the reader of the queue does not look inside to know where they go.
        if (_open.Remove(folder.Value, out OpenSegment? previous))
        {
            Seal(previous);
        }

        return Start(folder, month);
    }

    private OpenSegment Start(FolderName folder, ArchiveMonth month)
    {
        string directory = Path.Combine(_root, folder.Value);
        if (!Directory.Exists(directory))
        {
            NoteNewFolders();
            Directory.CreateDirectory(directory);
        }

        string name = string.Create(CultureInfo.InvariantCulture, $"{NextSequence(folder, directory):D10}.{month}{Open}");

        // No buffer of our own: a line is with the system as soon as it is written, and closing never has anything left to write.
        string path = Path.Combine(directory, name);
        var stream = new FileStream(
            path, FileMode.CreateNew, FileAccess.Write, FileShare.Read | FileShare.Delete, bufferSize: 0);
        _unsyncedFolders.Add(directory);
        var segment = new OpenSegment(month, path, stream);
        _open[folder.Value] = segment;
        return segment;
    }

    /// <summary>A new folder exists for certain only when the folder above it is flushed: the root of the queues too, the first time.</summary>
    private void NoteNewFolders()
    {
        if (!Directory.Exists(_root) && Path.GetDirectoryName(_root) is { Length: > 0 } above)
        {
            Directory.CreateDirectory(above);
            _unsyncedFolders.Add(above);
        }

        _unsyncedFolders.Add(_root);
    }

    /// <summary>Above every piece still in the folder, whatever its state, and above every number this run gave out.</summary>
    private long NextSequence(FolderName folder, string directory)
    {
        if (!_sequences.TryGetValue(folder.Value, out long last))
        {
            last = Directory.EnumerateFiles(directory).Select(SequenceOf).DefaultIfEmpty(0).Max();
        }

        _sequences[folder.Value] = last + 1;
        return last + 1;
    }

    private static long SequenceOf(string path) =>
        long.TryParse(Path.GetFileName(path).Split('.')[0], NumberStyles.None, CultureInfo.InvariantCulture, out long sequence) ? sequence : 0;

    private string[] Files(FolderName folder, string extension)
    {
        string directory = Path.Combine(_root, folder.Value);
        return Directory.Exists(directory)
            ? [.. Directory.EnumerateFiles(directory).Where(path => path.EndsWith(extension, StringComparison.Ordinal))]
            : [];
    }

    private List<OutboxSegment> Segments(FolderName folder, string extension) =>
        [.. Files(folder, extension).SelectMany(path => AsSegment(folder, path)).OrderBy(segment => segment.Sequence)];

    private static IEnumerable<OutboxSegment> AsSegment(FolderName folder, string path)
    {
        string[] parts = Path.GetFileName(path).Split('.');
        return parts.Length == 3 && ArchiveMonth.Parse(parts[1]) is { } month && SequenceOf(path) > 0
            ? [new OutboxSegment(folder, month, SequenceOf(path), path)]
            : [];
    }
}
