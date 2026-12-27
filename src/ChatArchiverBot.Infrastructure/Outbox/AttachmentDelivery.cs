using ChatArchiverBot.Application.Archiving;
using ChatArchiverBot.Application.Monitoring;
using ChatArchiverBot.Domain.Archive;
using ChatArchiverBot.Domain.Chats;
using ChatArchiverBot.Infrastructure.Files;
using Microsoft.Extensions.Logging;

namespace ChatArchiverBot.Infrastructure.Outbox;

/// <summary>
/// Fetches the files of the messages and puts each where its entry says it is. Works through the
/// lists the delivery of the lines leaves behind; a list is deleted when every file of it is in
/// the archive or is known never to come. Safe to run again after any failure: a file already
/// there in full is not written again. A chat that cannot be served does not hold the others up.
/// </summary>
public sealed partial class AttachmentDelivery : IArchiveReader
{
    /// <summary>What Telegram gives a bot: files of up to this size.</summary>
    public const long SizeLimit = 20 * 1024 * 1024;

    private const string GaveUp = "gave_up";
    private const int UntoldLimit = 100;

    /// <summary>A download that hangs must end by itself: every chat waits behind it.</summary>
    private static readonly TimeSpan DownloadWait = TimeSpan.FromMinutes(5);

    /// <summary>How long Telegram may keep failing for one file before the file is given up, so that it does not stop its chat for good.</summary>
    private static readonly TimeSpan PatienceWithSource = TimeSpan.FromHours(24);

    private readonly FileOutbox _outbox;
    private readonly IRemoteArchive _archive;
    private readonly LineAppender _outcomes;
    private readonly IAttachmentSource _source;
    private readonly IAdminNotifier _notifier;
    private readonly string _temporaryRoot;
    private readonly TimeProvider _clock;
    private readonly ILogger<AttachmentDelivery> _logger;

    /// <summary>Failures further apart than this are not one row: in between, the file was not asked for, as when the archive is out of reach.</summary>
    private static readonly TimeSpan RowBreak = TimeSpan.FromHours(1);

    /// <summary>Since when Telegram fails for a file in a row and when it last did, by the key of its entry. Kept in memory: a restart starts the count again.</summary>
    private readonly Dictionary<string, (DateTimeOffset Since, DateTimeOffset Last)> _failing = new(StringComparer.Ordinal);

    /// <summary>Notices no administrator has received yet: each pass tries them again. Kept in memory; the outcome itself is in the archive and in the log.</summary>
    private readonly Queue<string> _untold = new();

    /// <summary>
    /// The entries of each list whose file already has its outcome, while another file of the list keeps it waiting:
    /// the next pass does not report them a second time. Kept in memory: after a restart each is reported once more.
    /// </summary>
    private readonly Dictionary<string, HashSet<string>> _settled = new(StringComparer.Ordinal);

    public AttachmentDelivery(
        FileOutbox outbox,
        IRemoteArchive archive,
        IAttachmentSource source,
        IAdminNotifier notifier,
        StateLayout layout,
        TimeProvider clock,
        ILogger<AttachmentDelivery> logger)
    {
        ArgumentNullException.ThrowIfNull(layout);
        _outbox = outbox;
        _archive = archive;
        _outcomes = new LineAppender(archive);
        _source = source;
        _notifier = notifier;
        _temporaryRoot = layout.TemporaryRoot;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>Throws when a chat could not be served, after every other chat had its turn: the loop tries again.</summary>
    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        await TellWaitingAsync(cancellationToken);
        int failed = 0;
        foreach (FolderName folder in _outbox.Folders())
        {
            failed += await DeliverAsync(folder, cancellationToken) ? 0 : 1;
        }

        if (failed > 0)
        {
            throw new IOException($"The files of {failed} chats could not be delivered to the archive.");
        }
    }

    private async Task<bool> DeliverAsync(FolderName folder, CancellationToken cancellationToken)
    {
        try
        {
            foreach (OutboxSegment list in _outbox.PendingFiles(folder))
            {
                await WorkThroughAsync(list, cancellationToken);
            }

            return true;
        }
#pragma warning disable CA1031 // Whatever Telegram, the archive or the disk fails with, the list stays and the other chats go on.
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            // Only the kind of failure: the address of a download contains the token of the bot.
            LogNotDelivered(folder.Value, exception.GetType().Name);
            return false;
        }
    }

    private async Task WorkThroughAsync(OutboxSegment list, CancellationToken cancellationToken)
    {
        byte[] content = await File.ReadAllBytesAsync(list.Path, cancellationToken);
        HashSet<string> settled = SettledOf(list);
        foreach (ArchiveEntry entry in JsonLines.Split(content).Select(AttachmentLines.FileOf).OfType<ArchiveEntry>())
        {
            // Add says whether the entry is new here: a line repeated in the list has one file and one outcome.
            if (settled.Add(entry.Key.Value))
            {
                await SaveOrForgetAsync(list, entry, settled, cancellationToken);
            }
        }

        // Only now: every file of the list has its outcome in the archive.
        FileOutbox.Remove(list);
        _settled.Remove(list.Path);
    }

    private HashSet<string> SettledOf(OutboxSegment list)
    {
        if (!_settled.TryGetValue(list.Path, out HashSet<string>? settled))
        {
            settled = new HashSet<string>(StringComparer.Ordinal);
            _settled[list.Path] = settled;
        }

        return settled;
    }

    /// <summary>An entry whose file could not be settled is not settled: the next pass comes back to it.</summary>
    private async Task SaveOrForgetAsync(OutboxSegment list, ArchiveEntry entry, HashSet<string> settled, CancellationToken cancellationToken)
    {
        try
        {
            await SaveAsync(list, entry, entry.Content!.File!, cancellationToken); // FileOf gives only entries that carry a file.
        }
        catch
        {
            settled.Remove(entry.Key.Value);
            throw;
        }
    }

    private async Task SaveAsync(OutboxSegment list, ArchiveEntry entry, AttachedFile file, CancellationToken cancellationToken)
    {
        string place = file.Path!; // FileOf gives only files that have a place.
        AttachmentOutcome outcome = await FetchAsync(entry, file, $"{list.Folder.Value}/{place}", cancellationToken);
        byte[] line = AttachmentOutcomeLine.Write(entry, place, outcome.Status, outcome.Size, outcome.Reason, _clock.GetUtcNow());
        await _outcomes.AppendAsync($"{list.Folder.Value}/attachments/{list.Month}.jsonl", line, cancellationToken);
        if (outcome.IsSaved)
        {
            LogSaved(entry.Key.Value, list.Folder.Value, outcome.Size ?? 0);
            return;
        }

        LogNotSaved(entry.Key.Value, list.Folder.Value, outcome.Status, outcome.Reason);
        await TellAsync(NoticeOf(list.Folder, entry.MessageId!.Value.Value, outcome), cancellationToken);
    }

    private async Task<AttachmentOutcome> FetchAsync(ArchiveEntry entry, AttachedFile file, string path, CancellationToken cancellationToken)
    {
        long size = file.Size ?? -1;
        if (size > SizeLimit)
        {
            return AttachmentOutcome.TooLarge(size);
        }

        // The file of an earlier run that got as far as the archive: nothing is fetched and nothing is written a second time.
        if (await _archive.SizeAsync(path, cancellationToken) == size)
        {
            return AttachmentOutcome.Saved(size);
        }

        return await TransferAsync(entry, file, path, cancellationToken);
    }

    private async Task<AttachmentOutcome> TransferAsync(ArchiveEntry entry, AttachedFile file, string path, CancellationToken cancellationToken)
    {
        await using FileStream temporary = OpenTemporary();
        return await DownloadAsync(entry, file, temporary, cancellationToken) is { } refusal
            ? AttachmentOutcome.Failed(refusal)
            : await StoreAsync(path, temporary, cancellationToken);
    }

    /// <summary>
    /// A file of the same length is the same file, complete: a path belongs to one file only, and
    /// the bytes are written in order. Anything else under that name is what an interrupted run
    /// left, and is written over from the start.
    /// </summary>
    private async Task<AttachmentOutcome> StoreAsync(string path, FileStream temporary, CancellationToken cancellationToken)
    {
        long size = temporary.Length;
        if (await _archive.SizeAsync(path, cancellationToken) != size)
        {
            temporary.Position = 0;
            await _archive.WriteAsync(path, temporary, cancellationToken);
        }

        return AttachmentOutcome.Saved(size);
    }

    /// <summary>Null when the file is in <paramref name="temporary"/>; otherwise why it never will be.</summary>
    private async Task<string?> DownloadAsync(ArchiveEntry entry, AttachedFile file, FileStream temporary, CancellationToken cancellationToken)
    {
        string key = entry.Key.Value;
        await using var destination = new WatchedDestination(temporary);
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(DownloadWait);
            string? refusal = await _source.DownloadAsync(file.FileId, destination, limit.Token);
            _failing.Remove(key);
            return refusal;
        }
#pragma warning disable CA1031 // Any failure of the source may pass; only a long row of them ends in giving the file up.
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            // A disk that takes no bytes is ours to mend and says nothing about Telegram: it never costs a file.
            if (destination.Failed || !HasFailedTooLong(key))
            {
                throw;
            }

            _failing.Remove(key);
            return GaveUp;
        }
    }

    /// <summary>
    /// Counted from the first failure of a row of failures of Telegram for this very file, not from the age
    /// of the message, and the row starts again after a pause: a long outage of the archive must cost no file.
    /// </summary>
    private bool HasFailedTooLong(string key)
    {
        DateTimeOffset now = _clock.GetUtcNow();
        DateTimeOffset since = _failing.TryGetValue(key, out (DateTimeOffset Since, DateTimeOffset Last) row) && now - row.Last <= RowBreak
            ? row.Since
            : now;
        _failing[key] = (since, now);
        return now - since >= PatienceWithSource;
    }

    /// <summary>Removed by the system when it is closed, also when the process dies with it open on Windows; a leftover is written over.</summary>
    private FileStream OpenTemporary()
    {
        Directory.CreateDirectory(_temporaryRoot);
        return new FileStream(
            Path.Combine(_temporaryRoot, "attachment.tmp"),
            FileMode.Create,
            FileAccess.ReadWrite,
            FileShare.None,
            bufferSize: 81920,
            FileOptions.DeleteOnClose | FileOptions.Asynchronous);
    }

    /// <summary>Of the outcomes that are not "saved", only "too large" knows a size.</summary>
    private static string NoticeOf(FolderName folder, long message, AttachmentOutcome outcome) =>
        outcome.Size is { } size
            ? AttachmentNotice.TooLarge(folder.Value, message, size, SizeLimit)
            : AttachmentNotice.Refused(folder.Value, message, outcome.Reason ?? string.Empty);

    /// <summary>The outcome is in the archive and in the log already: a notice that cannot be sent stops nothing and is tried again.</summary>
    private async Task TellAsync(string text, CancellationToken cancellationToken)
    {
        if (_untold.Count > 0 || !await TrySendAsync(text, cancellationToken))
        {
            Keep(text);
        }
    }

    /// <summary>In the order they were written; stops at the first that still cannot be sent.</summary>
    private async Task TellWaitingAsync(CancellationToken cancellationToken)
    {
        while (_untold.TryPeek(out string? text) && await TrySendAsync(text, cancellationToken))
        {
            _untold.Dequeue();
        }
    }

    /// <summary>The oldest gives way when too many wait: the memory of a process is not the place for an endless list.</summary>
    private void Keep(string text)
    {
        if (_untold.Count == UntoldLimit)
        {
            _untold.Dequeue();
        }

        _untold.Enqueue(text);
    }

    /// <summary>False also when no administrator could be reached.</summary>
    private async Task<bool> TrySendAsync(string text, CancellationToken cancellationToken)
    {
        try
        {
            return await _notifier.SendAsync(text, cancellationToken) || NobodyReached();
        }
#pragma warning disable CA1031 // See above.
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            LogNoticeNotSent(exception.GetType().Name);
            return false;
        }
    }

    private bool NobodyReached()
    {
        LogNoticeNotSent("nobody reached");
        return false;
    }

    [LoggerMessage(EventId = 1410, EventName = "AttachmentSaved", Level = LogLevel.Information,
        Message = "File of {EntryKey} of {Folder} is in the archive: {Bytes} bytes")]
    private partial void LogSaved(string entryKey, string folder, long bytes);

    [LoggerMessage(EventId = 1411, EventName = "AttachmentNotSaved", Level = LogLevel.Warning,
        Message = "File of {EntryKey} of {Folder} is not in the archive and will not be: {Status} {Reason}")]
    private partial void LogNotSaved(string entryKey, string folder, string status, string? reason);

    [LoggerMessage(EventId = 1412, EventName = "AttachmentsNotDelivered", Level = LogLevel.Warning,
        Message = "Files of {Folder} are not delivered to the archive and stay listed on disk: {Failure}")]
    private partial void LogNotDelivered(string folder, string failure);

    [LoggerMessage(EventId = 1413, EventName = "AttachmentNoticeNotSent", Level = LogLevel.Warning,
        Message = "The notice about a file that is not in the archive could not be sent: {Failure}")]
    private partial void LogNoticeNotSent(string failure);
}
