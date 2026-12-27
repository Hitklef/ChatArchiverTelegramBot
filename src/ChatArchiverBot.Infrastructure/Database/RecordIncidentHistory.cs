using ChatArchiverBot.Application.Events;
using ChatArchiverBot.Domain;
using ChatArchiverBot.Domain.Monitoring;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace ChatArchiverBot.Infrastructure.Database;

/// <summary>
/// Keeps the history of incidents in <c>ops.incidents</c>. The history is a copy that may have
/// gaps: a database that is down must not turn every alert into one more failure.
/// </summary>
public sealed partial class RecordIncidentHistory : IEventReaction
{
    private const string Insert = """
        insert into ops.incidents (kind, subject, event, occurred_at, first_seen_at, occurrences, reason)
        values ($1, $2, $3, $4, $5, $6, $7)
        """;

    private readonly NpgsqlDataSource _database;
    private readonly ILogger<RecordIncidentHistory> _logger;

    public RecordIncidentHistory(NpgsqlDataSource database, ILogger<RecordIncidentHistory> logger)
    {
        _database = database;
        _logger = logger;
    }

    /// <summary>The write that was started last; the caller of <see cref="HandleAsync"/> does not wait for it.</summary>
    internal Task LastWrite { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// Starts the write and returns at once: the event comes from the path that archives messages,
    /// and a database that does not answer must not make that path wait for a connection timeout.
    /// </summary>
    public Task HandleAsync(IDomainEvent domainEvent, CancellationToken cancellationToken)
    {
        if (Describe(domainEvent) is { } change)
        {
            LastWrite = WriteAsync(change, CancellationToken.None);
        }

        return Task.CompletedTask;
    }

    private async Task WriteAsync(Change change, CancellationToken cancellationToken)
    {
        try
        {
            await using NpgsqlCommand command = _database.CreateCommand(Insert);
            command.Parameters.AddRange(Sql.All(
                Sql.Text(change.Incident.Key.Kind.ToString()),
                Sql.Text(change.Incident.Key.Subject),
                Sql.Text(change.Event),
                Sql.Instant(change.At),
                Sql.Instant(change.Incident.FirstSeenAt),
                Sql.Integer(change.Incident.Occurrences),
                Sql.Text(change.Incident.LastReason)
            ));
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is NpgsqlException or IOException or TimeoutException or InvalidOperationException)
        {
            LogHistoryNotWritten(exception, change.Incident.Key.ToString(), change.Event);
        }
    }

    private static Change? Describe(IDomainEvent domainEvent) => domainEvent switch
    {
        IncidentOpened opened => new Change("opened", opened.Incident, opened.At),
        IncidentReminderDue reminded => new Change("reminded", reminded.Incident, reminded.At),
        IncidentResolved resolved => new Change("resolved", resolved.Incident, resolved.At),
        _ => null,
    };

    [LoggerMessage(EventId = 3100, EventName = "IncidentHistoryNotWritten", Level = LogLevel.Warning,
        Message = "Incident {Incident} ({Change}) is not in the history: the database did not take it")]
    private partial void LogHistoryNotWritten(Exception exception, string incident, string change);

    private sealed record Change(string Event, IncidentState Incident, DateTimeOffset At);
}
