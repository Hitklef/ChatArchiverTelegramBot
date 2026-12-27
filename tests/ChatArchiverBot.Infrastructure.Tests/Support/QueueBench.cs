using ChatArchiverBot.Application.Events;
using ChatArchiverBot.Domain.Archive;
using ChatArchiverBot.Infrastructure.Outbox;
using ChatArchiverBot.Infrastructure.Remote;
using Microsoft.Extensions.Logging.Abstractions;

namespace ChatArchiverBot.Infrastructure.Tests.Support;

/// <summary>The queue on disk and its delivery, over an archive that can be told to fail.</summary>
internal sealed class QueueBench : IDisposable
{
    public QueueBench()
    {
        Outbox = new FileOutbox(Workspace.Layout);
        Archive = new FlakyArchive(new FolderArchive(Workspace.ArchiveRoot));
        Delivery = NewDelivery();
        Attachments = NewAttachments();
    }

    public Workspace Workspace { get; } = new();

    public FileOutbox Outbox { get; private set; }

    public FlakyArchive Archive { get; }

    public ReaderSignals Signals { get; } = new();

    public ArchiveDelivery Delivery { get; private set; }

    public StubSource Source { get; } = new();

    public AttachmentDelivery Attachments { get; private set; }

    /// <summary>Queues entries of the sample chat the way a batch does: appended, then confirmed by the disk.</summary>
    public void Queue(params ArchiveEntry[] entries)
    {
        Write(entries);
        Outbox.Flush();
    }

    public void Write(params ArchiveEntry[] entries)
    {
        foreach (ArchiveEntry entry in entries)
        {
            Outbox.Append(Sample.Folder, ArchiveMonth.Of(entry.OccurredAt, Sample.Kyiv), entry, Workspace.Clock.Now);
        }
    }

    public Task DeliverAsync() => Delivery.RunOnceAsync(CancellationToken.None);

    public Task FetchAsync() => Attachments.RunOnceAsync(CancellationToken.None);

    /// <summary>Queues the entries, delivers their lines and fetches their files.</summary>
    public async Task ArchiveAsync(params ArchiveEntry[] entries)
    {
        Queue(entries);
        await DeliverAsync();
        await FetchAsync();
    }

    /// <summary>The path of a file of the sample chat in the folder that stands for the archive.</summary>
    public string Archived(string relativePath) => Path.Combine([Workspace.ArchiveRoot, Sample.Folder.Value, .. relativePath.Split('/')]);

    /// <summary>The lines about files of the sample chat, as status and path.</summary>
    public string[] Outcomes() =>
        File.Exists(Archived("attachments/2026-12.jsonl"))
            ? [.. File.ReadAllLines(Archived("attachments/2026-12.jsonl")).Where(line => line.Length > 0).Select(Outcome)]
            : [];

    /// <summary>The process dies without closing anything properly and starts again over the same folder.</summary>
    public void Restart()
    {
        Outbox.Dispose();
        Outbox = new FileOutbox(Workspace.Layout);
        Delivery = NewDelivery();
        Attachments = NewAttachments();
    }

    /// <summary>The message ids in the file of the archive, in the order of its lines.</summary>
    public long[] Delivered(string? file = null) =>
        [.. EntryFile.Read(file ?? Workspace.MessagesFile).Select(entry => entry.MessageId!.Value.Value)];

    public void Dispose()
    {
        Outbox.Dispose();
        Signals.Dispose();
        Workspace.Dispose();
    }

    private static string Outcome(string line)
    {
        using var document = System.Text.Json.JsonDocument.Parse(line);
        return $"{document.RootElement.GetProperty("status").GetString()} {document.RootElement.GetProperty("path").GetString()}";
    }

    private AttachmentDelivery NewAttachments() =>
        new(Outbox, Archive, Source, Workspace.Notifier, Workspace.Layout, Workspace.Clock, NullLogger<AttachmentDelivery>.Instance);

    private ArchiveDelivery NewDelivery() =>
        new(Outbox, Archive, Signals, Workspace.Clock, NullLogger<ArchiveDelivery>.Instance);
}
