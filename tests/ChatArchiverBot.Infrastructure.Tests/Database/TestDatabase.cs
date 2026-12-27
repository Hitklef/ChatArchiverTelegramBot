using ChatArchiverBot.Infrastructure.Database;
using Npgsql;

namespace ChatArchiverBot.Infrastructure.Tests.Database;

/// <summary>
/// The database the tests of category <c>Database</c> run against. Without the variable they
/// fail and say what to set: a skipped test looks like a passed one.
/// </summary>
internal static class TestDatabase
{
    public const string Category = "Database";

    /// <summary>The tests of this category wipe one database, so they never run side by side.</summary>
    public const string Collection = "Database";

    public const string Variable = "CHATARCHIVER_TEST_DB";

    /// <summary>
    /// Only in the database for tests may the role create a schema; in the one the bot works with
    /// it has no such right. So the right itself tells the two apart, for an ordinary role: a
    /// superuser has it everywhere and is refused.
    /// </summary>
    private const string MayCreateSchemas = """
        select has_database_privilege(current_user, current_database(), 'CREATE')
           and not (select rolsuper from pg_catalog.pg_roles where rolname = current_user)
        """;

    /// <summary>An empty database with every migration applied.</summary>
    public static async Task<NpgsqlDataSource> CreateAsync()
    {
        NpgsqlDataSource database = await CreateEmptyAsync();
        await new Migrator(database).MigrateAsync(CancellationToken.None);
        return database;
    }

    /// <summary>
    /// The three schemas of the bot, dropped and created again, and nothing in them. The bot does
    /// not create its schemas, so the test creates them itself.
    /// </summary>
    public static async Task<NpgsqlDataSource> CreateEmptyAsync()
    {
        string connection = Environment.GetEnvironmentVariable(Variable)
            ?? throw new InvalidOperationException(
                $"Set {Variable} to the connection string of a PostgreSQL database for tests. Its role "
                + "may create schemas there and is not a superuser. It is wiped by every test, for example: "
                + "Host=localhost;Port=5432;Database=tests;Username=tester;Password=...");
        NpgsqlDataSource database = NpgsqlDataSource.Create(connection);
        await RequireTestDatabaseAsync(database);
        foreach (string schema in Migrator.RequiredSchemas)
        {
            await ExecuteAsync(database, $"drop schema if exists {schema} cascade; create schema {schema};");
        }

        return database;
    }

    public static async Task ExecuteAsync(NpgsqlDataSource database, string sql)
    {
#pragma warning disable CA2100 // The statement is written in the test itself.
        await using NpgsqlCommand command = database.CreateCommand(sql);
#pragma warning restore CA2100
        await command.ExecuteNonQueryAsync(CancellationToken.None);
    }

    public static async Task<object> ScalarAsync(NpgsqlDataSource database, string sql)
    {
#pragma warning disable CA2100 // The statement is written in the test itself.
        await using NpgsqlCommand command = database.CreateCommand(sql);
#pragma warning restore CA2100
        return (await command.ExecuteScalarAsync(CancellationToken.None))!;
    }

    public static async Task<long> CountAsync(NpgsqlDataSource database, string table) =>
        (long)await ScalarAsync(database, $"select count(*) from {table}");

    /// <summary>Refuses to wipe anything that does not look like the database for tests.</summary>
    private static async Task RequireTestDatabaseAsync(NpgsqlDataSource database)
    {
        if (!(bool)await ScalarAsync(database, MayCreateSchemas))
        {
            await database.DisposeAsync();
            throw new InvalidOperationException(
                $"{Variable} does not point at the database for tests: its role may not create schemas here, as in "
                + "the one the bot works with, or is a superuser, who may everywhere. Nothing was dropped. "
                + "Point it at a database for tests, with an ordinary role that may create schemas there.");
        }
    }
}
