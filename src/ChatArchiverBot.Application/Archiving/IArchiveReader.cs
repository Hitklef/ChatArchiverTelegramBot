namespace ChatArchiverBot.Application.Archiving;

/// <summary>Something that empties the outbox one step further: delivery to the archive, the copy in the database.</summary>
public interface IArchiveReader
{
    /// <summary>Processes everything not yet processed. Safe to call again after any failure.</summary>
    Task RunOnceAsync(CancellationToken cancellationToken);
}
