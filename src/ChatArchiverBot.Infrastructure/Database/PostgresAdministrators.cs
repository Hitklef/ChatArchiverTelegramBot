using ChatArchiverBot.Application.Administration;
using ChatArchiverBot.Domain.Chats;
using Npgsql;

namespace ChatArchiverBot.Infrastructure.Database;

/// <summary>
/// The administrators in the database. A change and its record in the history are one statement:
/// the record is written only when a row really changed, and the answer says whether it did.
/// </summary>
public sealed class PostgresAdministrators : IAdministratorStore
{
    private const string Read = "select user_id, name, added_by, added_at from archive.administrators order by added_at, user_id";

    private const string Insert = """
        with changed as (
            insert into archive.administrators (user_id, name, added_by, added_at)
            values ($1, $2, $3, $4)
            on conflict (user_id) do nothing
            returning user_id, name, added_by, added_at
        )
        insert into archive.administrator_changes (action, user_id, name, changed_by, changed_at)
        select 'added', user_id, name, added_by, added_at from changed
        """;

    private const string Delete = """
        with changed as (
            delete from archive.administrators where user_id = $1
            returning user_id, name
        )
        insert into archive.administrator_changes (action, user_id, name, changed_by, changed_at)
        select 'removed', user_id, name, $2, $3 from changed
        """;

    private readonly NpgsqlDataSource _database;

    public PostgresAdministrators(NpgsqlDataSource database)
    {
        _database = database;
    }

    public Task<IReadOnlyList<Administrator>> ReadAsync(CancellationToken cancellationToken) =>
        GuardedAsync(ReadAllAsync, cancellationToken);

    public Task<bool> AddAsync(Administrator administrator, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(administrator);
        return ChangeAsync(
            Insert,
            Sql.All(Sql.Number(administrator.Id.Value), Sql.Text(administrator.Name), Sql.Number(administrator.AddedBy.Value), Sql.Instant(administrator.AddedAt)),
            cancellationToken);
    }

    public Task<bool> RemoveAsync(Administrator administrator, UserId removedBy, DateTimeOffset removedAt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(administrator);
        return ChangeAsync(
            Delete, Sql.All(Sql.Number(administrator.Id.Value), Sql.Number(removedBy.Value), Sql.Instant(removedAt)), cancellationToken);
    }

    /// <summary>True when a row changed: the statement then wrote exactly one record of the history.</summary>
    private Task<bool> ChangeAsync(string statement, NpgsqlParameter[] parameters, CancellationToken cancellationToken) =>
        GuardedAsync(
            async token =>
            {
                await using NpgsqlCommand command = _database.CreateCommand(statement);
                command.Parameters.AddRange(parameters);
                return await command.ExecuteNonQueryAsync(token) > 0;
            },
            cancellationToken);

    private async Task<IReadOnlyList<Administrator>> ReadAllAsync(CancellationToken cancellationToken)
    {
        var administrators = new List<Administrator>();
        await using NpgsqlCommand command = _database.CreateCommand(Read);
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            administrators.Add(new Administrator(
                new UserId(reader.GetInt64(0)), reader.GetString(1), new UserId(reader.GetInt64(2)), reader.GetFieldValue<DateTimeOffset>(3)));
        }

        return administrators;
    }

    private static async Task<T> GuardedAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        try
        {
            return await work(cancellationToken);
        }
#pragma warning disable CA1031 // Whatever keeps the database from answering, the answer is the same: the list is not available now.
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            throw new AdministratorsUnavailableException("The list of administrators in the database cannot be read or changed now.", exception);
        }
    }
}
