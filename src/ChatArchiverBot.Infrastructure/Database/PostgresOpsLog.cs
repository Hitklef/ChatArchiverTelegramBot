using Npgsql;

namespace ChatArchiverBot.Infrastructure.Database;

/// <summary>Writes log records into <c>ops.log</c>, a batch in one round trip.</summary>
public sealed class PostgresOpsLog : IOpsLogStore
{
    private const string Insert = """
        insert into ops.log (logged_at, level, category, event_id, event_name, message, fields, exception)
        values ($1, $2, $3, $4, $5, $6, $7, $8)
        """;

    private readonly NpgsqlDataSource _database;

    public PostgresOpsLog(NpgsqlDataSource database)
    {
        _database = database;
    }

    public async Task WriteAsync(IReadOnlyList<LogRecord> records, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(records);
        await using NpgsqlBatch batch = _database.CreateBatch();
        foreach (LogRecord record in records)
        {
            batch.BatchCommands.Add(CommandFor(record));
        }

        await batch.ExecuteNonQueryAsync(cancellationToken);
    }

    private static NpgsqlBatchCommand CommandFor(LogRecord record)
    {
        var command = new NpgsqlBatchCommand(Insert);
        command.Parameters.AddRange(Sql.All(
            Sql.Instant(record.LoggedAt),
            Sql.Text(record.Level.ToString()),
            Sql.Text(record.Category),
            Sql.Integer(record.EventId),
            Sql.Text(record.EventName),
            Sql.Text(record.Message),
            Sql.Json(record.Fields),
            Sql.Text(record.Exception)
        ));
        return command;
    }
}
