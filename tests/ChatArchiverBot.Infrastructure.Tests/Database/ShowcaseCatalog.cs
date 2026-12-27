using Npgsql;

namespace ChatArchiverBot.Infrastructure.Tests.Database;

/// <summary>What the catalog of PostgreSQL says about schema <c>archive_api</c>.</summary>
internal static class ShowcaseCatalog
{
    private const string Columns = """
        select c.relname, a.attnum, a.attname, format_type(a.atttypid, a.atttypmod)
        from pg_class c
        join pg_namespace n on n.oid = c.relnamespace
        join pg_attribute a on a.attrelid = c.oid
        where n.nspname = 'archive_api' and c.relkind in ('v', 'm')
          and a.attnum > 0 and not a.attisdropped
        order by c.relname, a.attnum
        """;

    private const string Views = """
        select c.relname, pg_get_viewdef(c.oid, true)
        from pg_class c
        join pg_namespace n on n.oid = c.relnamespace
        where n.nspname = 'archive_api' and c.relkind in ('v', 'm')
        order by c.relname
        """;

    private const string Functions = """
        select pg_get_functiondef(p.oid)
        from pg_proc p
        join pg_namespace n on n.oid = p.pronamespace
        where n.nspname = 'archive_api' and p.prokind = 'f'
        order by p.proname, pg_get_function_identity_arguments(p.oid)
        """;

    /// <summary>Tables, sequences and anything else that is not a view: the showcase holds none.</summary>
    public const string NotViews = """
        select c.relname::text
        from pg_class c
        join pg_namespace n on n.oid = c.relnamespace
        where n.nspname = 'archive_api' and c.relkind not in ('v', 'm')
        order by c.relname
        """;

    /// <summary>Views that read with the rights of the caller, who has none on the tables.</summary>
    public const string InvokerViews = """
        select c.relname::text
        from pg_class c
        join pg_namespace n on n.oid = c.relnamespace
        where n.nspname = 'archive_api' and c.relkind = 'v'
          and exists (select 1 from unnest(c.reloptions) as o(entry) where o.entry like 'security_invoker=%')
        order by c.relname
        """;

    /// <summary>Procedures, aggregates and window functions: the snapshot lists plain functions only.</summary>
    public const string NotFunctions = """
        select p.oid::regprocedure::text
        from pg_proc p
        join pg_namespace n on n.oid = p.pronamespace
        where n.nspname = 'archive_api' and p.prokind <> 'f'
        order by 1
        """;

    /// <summary>
    /// Functions that are not security definer, or whose search_path is not fixed to the schemas
    /// of the bot and pg_catalog with pg_temp last: any other schema on the path lets its owner
    /// put an object in front of the one the function meant.
    /// </summary>
    public const string UnsafeFunctions = """
        select p.oid::regprocedure::text
        from pg_proc p
        join pg_namespace n on n.oid = p.pronamespace
        where n.nspname = 'archive_api' and p.prokind = 'f'
          and (not p.prosecdef
               or not exists (
                   select 1 from unnest(p.proconfig) as o(entry)
                   where o.entry ~ '^search_path=("?(pg_catalog|archive|ops|archive_api)"?,\s*)*"?pg_temp"?$'))
        order by 1
        """;

    public static async Task<string> SnapshotAsync(NpgsqlDataSource database) =>
        ShowcaseSnapshot.Compose(
            await ReadAsync(database, Columns, row => new ShowcaseColumn(row.GetString(0), row.GetInt16(1), row.GetString(2), row.GetString(3))),
            await ReadAsync(database, Views, row => new ShowcaseView(row.GetString(0), row.GetString(1))),
            await ReadAsync(database, Functions, row => row.GetString(0)));

    public static Task<List<string>> NamesAsync(NpgsqlDataSource database, string sql) =>
        ReadAsync(database, sql, row => row.GetString(0));

    private static async Task<List<T>> ReadAsync<T>(NpgsqlDataSource database, string sql, Func<NpgsqlDataReader, T> read)
    {
        var rows = new List<T>();
#pragma warning disable CA2100 // Every statement is a constant of this class.
        await using NpgsqlCommand command = database.CreateCommand(sql);
#pragma warning restore CA2100
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(CancellationToken.None);
        while (await reader.ReadAsync(CancellationToken.None))
        {
            rows.Add(read(reader));
        }

        return rows;
    }
}
