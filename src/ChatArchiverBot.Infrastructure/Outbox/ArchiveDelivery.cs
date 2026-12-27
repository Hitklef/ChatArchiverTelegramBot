using ChatArchiverBot.Application.Archiving;
using ChatArchiverBot.Application.Events;
using ChatArchiverBot.Domain.Archive;
using ChatArchiverBot.Domain.Chats;
using Microsoft.Extensions.Logging;

namespace ChatArchiverBot.Infrastructure.Outbox;

/// <summary>
/// Empties the queues into the archive: the lines of each closed piece are added to the end of
/// the month file of the chat. Within a chat strictly in order; a chat that cannot be delivered
/// does not hold the others up.
/// </summary>
public sealed partial class ArchiveDelivery : IArchiveReader
{
    private readonly FileOutbox _outbox;
    private readonly LineAppender _archive;
    private readonly ReaderSignals _signals;
    private readonly TimeProvider _clock;
    private readonly ILogger<ArchiveDelivery> _logger;

    public ArchiveDelivery(
        FileOutbox outbox, IRemoteArchive archive, ReaderSignals signals, TimeProvider clock, ILogger<ArchiveDelivery> logger)
    {
        _outbox = outbox;
        _archive = new LineAppender(archive);
        _signals = signals;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>Throws when a chat could not be delivered, after every other chat had its turn: the loop tries again.</summary>
    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        int failed = 0;
        foreach (FolderName folder in _outbox.Folders())
        {
            failed += await DeliverAsync(folder, cancellationToken) ? 0 : 1;
        }

        if (failed > 0)
        {
            throw new IOException($"The queues of {failed} chats could not be delivered to the archive.");
        }
    }

    private async Task<bool> DeliverAsync(FolderName folder, CancellationToken cancellationToken)
    {
        try
        {
            foreach (OutboxSegment segment in _outbox.Close(folder))
            {
                await SendAsync(segment, cancellationToken);
            }

            return true;
        }
#pragma warning disable CA1031 // Whatever the archive or the disk fails with, the queue keeps the lines and the other chats go on.
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            // Only the kind of failure: the text of an exception from the transport is not ours to trust with an address or a name.
            LogNotDelivered(folder.Value, exception.GetType().Name);
            return false;
        }
    }

    private async Task SendAsync(OutboxSegment segment, CancellationToken cancellationToken)
    {
        byte[] lines = await File.ReadAllBytesAsync(segment.Path, cancellationToken);
        if (lines.Length > 0)
        {
            await _archive.AppendAsync($"{segment.Folder.Value}/messages/{segment.Month}.jsonl", lines, cancellationToken);
        }

        // Before the piece is called sent: a crash in between sends the piece again and writes the same list again.
        byte[] withFiles = AttachmentLines.Of(lines);
        if (withFiles.Length > 0)
        {
            await FileOutbox.QueueFilesAsync(segment, withFiles, cancellationToken);
        }

        // From here on a crash repeats nothing: the piece is known to be in the archive.
        FileOutbox.MarkSent(segment);
        _signals.Database.Notify(_clock.GetUtcNow());
        if (withFiles.Length > 0)
        {
            _signals.Attachments.Notify(_clock.GetUtcNow());
        }

        LogDelivered(segment.Folder.Value, segment.Month, lines.Length);
    }

    [LoggerMessage(EventId = 1400, EventName = "QueueDelivered", Level = LogLevel.Information,
        Message = "Queue of {Folder} delivered to the archive: month {Month}, {Bytes} bytes")]
    private partial void LogDelivered(string folder, ArchiveMonth month, int bytes);

    [LoggerMessage(EventId = 1401, EventName = "QueueNotDelivered", Level = LogLevel.Warning,
        Message = "Queue of {Folder} is not delivered to the archive and stays on disk: {Failure}")]
    private partial void LogNotDelivered(string folder, string failure);
}
