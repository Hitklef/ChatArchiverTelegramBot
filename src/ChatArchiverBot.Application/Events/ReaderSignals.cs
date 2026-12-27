using ChatArchiverBot.Domain.Monitoring;

namespace ChatArchiverBot.Application.Events;

/// <summary>The signals of the readers of the outbox.</summary>
public sealed class ReaderSignals : IDisposable
{
    public ReaderSignal Archive { get; } = new("delivery to the archive", IncidentKind.ArchiveLagging);

    public ReaderSignal Database { get; } = new("database copy", IncidentKind.DatabaseUnavailable);

    public ReaderSignal Attachments { get; } = new("delivery of attachments", IncidentKind.AttachmentsLagging);

    public IReadOnlyList<ReaderSignal> All => [Archive, Database, Attachments];

    public void NotifyAll(DateTimeOffset now)
    {
        foreach (ReaderSignal signal in All)
        {
            signal.Notify(now);
        }
    }

    public void Dispose()
    {
        Archive.Dispose();
        Database.Dispose();
        Attachments.Dispose();
    }
}
