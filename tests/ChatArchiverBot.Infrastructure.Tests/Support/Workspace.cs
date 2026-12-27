using ChatArchiverBot.Application.Events;
using ChatArchiverBot.Application.Monitoring;
using ChatArchiverBot.Domain.Monitoring;
using ChatArchiverBot.Infrastructure.Files;
using Microsoft.Extensions.Logging.Abstractions;

namespace ChatArchiverBot.Infrastructure.Tests.Support;

/// <summary>A folder of its own for one test, with the state of the bot and a folder standing for the archive inside, removed afterwards.</summary>
internal sealed class Workspace : IDisposable
{
    public Workspace()
    {
        Root = Path.Combine(Path.GetTempPath(), "chatarchiver-tests", Guid.NewGuid().ToString("N"));
        Layout = new StateLayout(Path.Combine(Root, "state"));
        Clock = new FixedClock(Sample.At(14, 12, 0));
        Rules = new AlertRules(new Dictionary<IncidentKind, TimeSpan>(), [TimeSpan.FromHours(1)]);
        Desk = new IncidentDesk(
            new IncidentBoardFile(Layout, Rules),
            Notifier,
            new DomainEventDispatcher([], NullLogger<DomainEventDispatcher>.Instance),
            Sample.Kyiv,
            Clock,
            NullLogger<IncidentDesk>.Instance);
    }

    public string Root { get; }

    public StateLayout Layout { get; }

    public FixedClock Clock { get; }

    public AlertRules Rules { get; }

    public RecordingNotifier Notifier { get; } = new();

    public StoredChats Backup { get; } = new();

    public IncidentDesk Desk { get; }

    public ChatRegistryFile RegistryStore() => new(Layout, Clock, Backup, NullLogger<ChatRegistryFile>.Instance);

    public string ArchiveRoot => Path.Combine(Root, "archive");

    public string QueueFolder => Path.Combine(Layout.OutboxRoot, Sample.Folder.Value);

    public string MessagesFile => Path.Combine(ArchiveRoot, Sample.Folder.Value, "messages", "2026-12.jsonl");

    /// <summary>The names of the pieces in the queue of the sample chat, in order.</summary>
    public string[] QueueFiles() =>
        Directory.Exists(QueueFolder) ? [.. Directory.EnumerateFiles(QueueFolder).Select(path => Path.GetFileName(path)!).Order(StringComparer.Ordinal)] : [];

    public void Dispose()
    {
        Desk.Dispose();
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }
}
