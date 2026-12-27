namespace ChatArchiverBot.Infrastructure.Database;

/// <summary>Where the log records end up.</summary>
public interface IOpsLogStore
{
    Task WriteAsync(IReadOnlyList<LogRecord> records, CancellationToken cancellationToken);
}
