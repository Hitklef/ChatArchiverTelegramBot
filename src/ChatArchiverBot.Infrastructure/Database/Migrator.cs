using System.Reflection;
using Npgsql;

namespace ChatArchiverBot.Infrastructure.Database;

/// <summary>
/// Brings the database to the version of the code. The migrations are SQL files built into the
/// assembly; each is applied once, in the order of its name, in its own transaction.
/// </summary>
public sealed class Migrator
{
    /// <summary>
    /// The schemas the bot lives in. The last one is its showcase: the views and functions other
    /// applications may read. All three are created beforehand by whoever manages the database and
    /// owned by the role of the bot; the bot itself needs no right to create a schema.
    /// </summary>
    public static readonly IReadOnlyList<string> RequiredSchemas = ["archive", "ops", "archive_api"];

    private const string ExistingSchemas = "select nspname::text from pg_catalog.pg_namespace where nspname = any($1)";

    private const string Prepare = """
        create table if not exists archive.schema_migrations (
            version    text        primary key,
            applied_at timestamptz not null default now()
        );
        """;

    private const string Applied = "select version from archive.schema_migrations";
    private const string Remember = "insert into archive.schema_migrations (version) values ($1)";
    private const string ResourcePrefix = "ChatArchiverBot.Infrastructure.Database.Migrations.";

    private readonly NpgsqlDataSource _database;

    public Migrator(NpgsqlDataSource database)
    {
        _database = database;
    }

    /// <summary>Returns the versions applied by this call; none when the database is up to date.</summary>
    public async Task<IReadOnlyList<string>> MigrateAsync(CancellationToken cancellationToken)
    {
        await using NpgsqlConnection connection = await _database.OpenConnectionAsync(cancellationToken);
        await RequireSchemasAsync(connection, cancellationToken);
        await ExecuteAsync(connection, Prepare, cancellationToken);
        HashSet<string> applied = await ReadAppliedAsync(connection, cancellationToken);
        string[] pending = [.. Versions().Where(version => !applied.Contains(version))];
        foreach (string version in pending)
        {
            await ApplyAsync(connection, version, cancellationToken);
        }

        return pending;
    }

    private static async Task RequireSchemasAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        var existing = new HashSet<string>(StringComparer.Ordinal);
        await using var command = new NpgsqlCommand(ExistingSchemas, connection);
        command.Parameters.Add(new NpgsqlParameter { Value = RequiredSchemas.ToArray() });
        await using (NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                existing.Add(reader.GetString(0));
            }
        }

        string[] missing = [.. RequiredSchemas.Where(schema => !existing.Contains(schema))];
        if (missing.Length > 0)
        {
            throw SchemaMissingException.For(missing);
        }
    }

    private static IEnumerable<string> Versions() =>
        typeof(Migrator).Assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal))
            .Select(name => name[ResourcePrefix.Length..^".sql".Length])
            .Order(StringComparer.Ordinal);

    private static async Task<string> ReadScriptAsync(string version, CancellationToken cancellationToken)
    {
        Assembly assembly = typeof(Migrator).Assembly;
        await using Stream script = assembly.GetManifestResourceStream($"{ResourcePrefix}{version}.sql")
            ?? throw new InvalidOperationException($"Migration {version} is not built into the assembly.");
        using var reader = new StreamReader(script);
        return await reader.ReadToEndAsync(cancellationToken);
    }

    private static async Task<HashSet<string>> ReadAppliedAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        var applied = new HashSet<string>(StringComparer.Ordinal);
        await using var command = new NpgsqlCommand(Applied, connection);
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            applied.Add(reader.GetString(0));
        }

        return applied;
    }

    private static async Task ApplyAsync(NpgsqlConnection connection, string version, CancellationToken cancellationToken)
    {
        string script = await ReadScriptAsync(version, cancellationToken);
        await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);
        await ExecuteAsync(connection, script, cancellationToken);
        await using (var remember = new NpgsqlCommand(Remember, connection))
        {
            remember.Parameters.Add(Sql.Text(version));
            await remember.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string script, CancellationToken cancellationToken)
    {
#pragma warning disable CA2100 // The text is a constant or a migration built into this assembly, never input.
        await using var command = new NpgsqlCommand(script, connection);
#pragma warning restore CA2100
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
