using ChatArchiverBot.Domain.Chats;
using ChatArchiverBot.Domain.Monitoring;
using ChatArchiverBot.Infrastructure.Database;
using ChatArchiverBot.Infrastructure.Files;
using ChatArchiverBot.Infrastructure.Outbox;
using ChatArchiverBot.Infrastructure.Tests.Support;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace ChatArchiverBot.Infrastructure.Tests.Database;

[Collection(TestDatabase.Collection)]
[Trait("Category", TestDatabase.Category)]
public sealed class DatabaseTests : IDisposable
{
    private readonly Workspace _workspace = new();

    public void Dispose() => _workspace.Dispose();

    [Fact]
    public async Task Second_migration_run_changes_nothing()
    {
        await using NpgsqlDataSource database = await TestDatabase.CreateAsync();

        IReadOnlyList<string> again = await new Migrator(database).MigrateAsync(CancellationToken.None);

        Assert.Empty(again);
        Assert.Equal(3, await TestDatabase.CountAsync(database, "archive.schema_migrations"));
    }

    [Fact]
    public async Task Migration_stops_and_names_the_schema_the_database_repository_did_not_create()
    {
        await using NpgsqlDataSource database = await TestDatabase.CreateEmptyAsync();
        await TestDatabase.ExecuteAsync(database, "drop schema archive_api cascade");

        SchemaMissingException failure = await Assert.ThrowsAsync<SchemaMissingException>(
            () => new Migrator(database).MigrateAsync(CancellationToken.None));

        Assert.Contains("archive_api", failure.Message, StringComparison.Ordinal);
        Assert.Equal(0L, await TestDatabase.ScalarAsync(database, "select count(*) from pg_tables where schemaname in ('archive', 'ops')"));
    }

    [Fact]
    public async Task Delivered_piece_is_copied_and_then_deleted()
    {
        await using NpgsqlDataSource database = await TestDatabase.CreateAsync();
        using var queue = new QueueBench();
        queue.Queue(Sample.Text(1, Sample.At(14, 9, 0), Sample.Ivan, "раз"), Sample.Text(2, Sample.At(14, 9, 1), Sample.Ivan, "два"));
        await queue.DeliverAsync();

        await Copier(queue, database).RunOnceAsync(CancellationToken.None);

        Assert.Equal(2, await TestDatabase.CountAsync(database, "archive.messages"));
        Assert.Equal(1, await TestDatabase.CountAsync(database, "archive.messages where key = 'm:-1001234:1' and text = 'раз'"));
        Assert.Empty(queue.Workspace.QueueFiles());
    }

    [Fact]
    public async Task Piece_not_yet_in_the_archive_is_left_alone()
    {
        await using NpgsqlDataSource database = await TestDatabase.CreateAsync();
        using var queue = new QueueBench();
        queue.Queue(Sample.Text(1, Sample.At(14, 9, 0), Sample.Ivan, "раз"));

        await Copier(queue, database).RunOnceAsync(CancellationToken.None);

        Assert.Equal(0, await TestDatabase.CountAsync(database, "archive.messages"));
        Assert.Single(queue.Workspace.QueueFiles());
    }

    [Fact]
    public async Task Repeated_entry_has_one_row()
    {
        await using NpgsqlDataSource database = await TestDatabase.CreateAsync();
        using var queue = new QueueBench();
        queue.Queue(Sample.Text(1, Sample.At(14, 9, 0), Sample.Ivan, "раз"), Sample.Text(1, Sample.At(14, 9, 0), Sample.Ivan, "раз"));
        await queue.DeliverAsync();
        await Copier(queue, database).RunOnceAsync(CancellationToken.None);
        queue.Queue(Sample.Text(1, Sample.At(14, 9, 0), Sample.Ivan, "раз"));
        await queue.DeliverAsync();

        await Copier(queue, database).RunOnceAsync(CancellationToken.None);

        Assert.Equal(1, await TestDatabase.CountAsync(database, "archive.messages"));
        Assert.Empty(queue.Workspace.QueueFiles());
    }

    [Fact]
    public async Task Chats_follow_the_registry()
    {
        await using NpgsqlDataSource database = await TestDatabase.CreateAsync();
        var store = _workspace.RegistryStore();
        ChatRegistry registry = await store.LoadAsync(CancellationToken.None);
        registry.Register(new BotAddition(Sample.Chat, "ЖК Соняшник", new UserId(1), Sample.At(14, 9, 0)), new Administrators([new UserId(1)]), 140);
        await store.SaveAsync(registry, CancellationToken.None);
        using var outbox = new FileOutbox(_workspace.Layout);
        var copier = new DatabaseCopier(_workspace.Layout, outbox, database, NullLogger<DatabaseCopier>.Instance);
        await copier.RunOnceAsync(CancellationToken.None);
        registry.MarkRemoved(Sample.Chat, ArchivingStop.RemovedBy(new UserId(1), "Адмін", Sample.At(14, 9, 5)));
        await store.SaveAsync(registry, CancellationToken.None);

        await copier.RunOnceAsync(CancellationToken.None);

        Assert.Equal(1, await TestDatabase.CountAsync(database, "archive.chats"));
        Assert.Equal(0, await TestDatabase.CountAsync(database, "archive.chats where is_active"));
    }

    [Fact]
    public async Task Chats_are_read_back_from_the_database_as_the_registry_had_them()
    {
        await using NpgsqlDataSource database = await TestDatabase.CreateAsync();
        ChatRegistryFile store = _workspace.RegistryStore();
        ChatRegistry registry = await store.LoadAsync(CancellationToken.None);
        registry.Register(new BotAddition(new ChatId(-5), "ЖК Соняшник", new UserId(1), Sample.At(14, 9, 0)), new Administrators([new UserId(1)]), 140);
        registry.Migrate(new ChatId(-5), Sample.Chat);
        await store.SaveAsync(registry, CancellationToken.None);
        using var queue = new FileOutbox(_workspace.Layout);
        await new DatabaseCopier(_workspace.Layout, queue, database, NullLogger<DatabaseCopier>.Instance).RunOnceAsync(CancellationToken.None);

        IReadOnlyList<ArchivedChatState> read = await new DatabaseChatBackup(database).ReadAsync(CancellationToken.None);

        ArchivedChatState expected = Assert.Single(registry.Chats).ToState();
        ArchivedChatState actual = Assert.Single(read);
        Assert.Equal(expected with { PreviousChatIds = [] }, actual with { PreviousChatIds = [] });
        Assert.Equal(expected.PreviousChatIds, actual.PreviousChatIds);
    }

    [Fact]
    public async Task Database_out_of_reach_is_said_so_and_is_not_an_empty_list()
    {
        await using NpgsqlDataSource nowhere = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=1");

        await Assert.ThrowsAsync<ChatArchiverBot.Application.Chats.RegistryUnavailableException>(
            () => new DatabaseChatBackup(nowhere).ReadAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Administrator_and_the_record_of_the_change_are_stored_and_removed_together()
    {
        await using NpgsqlDataSource database = await TestDatabase.CreateAsync();
        var store = new PostgresAdministrators(database);
        var olena = new Administrator(new UserId(42), "Олена Коваль", new UserId(1), Sample.At(14, 9, 0));

        bool added = await store.AddAsync(olena, CancellationToken.None);
        bool addedAgain = await store.AddAsync(olena with { Name = "Інше" }, CancellationToken.None);
        IReadOnlyList<Administrator> stored = await store.ReadAsync(CancellationToken.None);
        bool removed = await store.RemoveAsync(olena, new UserId(1), Sample.At(14, 9, 5), CancellationToken.None);
        bool removedAgain = await store.RemoveAsync(olena, new UserId(1), Sample.At(14, 9, 6), CancellationToken.None);

        Assert.Equal((true, false, true, false), (added, addedAgain, removed, removedAgain));

        Assert.Equal([olena], stored);
        Assert.Empty(await store.ReadAsync(CancellationToken.None));
        Assert.Equal(1, await TestDatabase.CountAsync(database, "archive.administrator_changes where action = 'added' and user_id = 42"));
        Assert.Equal(1, await TestDatabase.CountAsync(database, "archive.administrator_changes where action = 'removed' and changed_by = 1"));
    }

    [Fact]
    public async Task Administrators_out_of_reach_are_said_so()
    {
        await using NpgsqlDataSource nowhere = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=1");

        await Assert.ThrowsAsync<ChatArchiverBot.Application.Administration.AdministratorsUnavailableException>(
            () => new PostgresAdministrators(nowhere).ReadAsync(CancellationToken.None));
    }

    private static DatabaseCopier Copier(QueueBench queue, NpgsqlDataSource database) =>
        new(queue.Workspace.Layout, queue.Outbox, database, NullLogger<DatabaseCopier>.Instance);

    [Fact]
    public async Task Log_and_incident_history_are_written()
    {
        await using NpgsqlDataSource database = await TestDatabase.CreateAsync();
        var record = new LogRecord(_workspace.Clock.Now, LogLevel.Warning, "Tests", 7, "Seven", "повідомлення", "{\"Field\":\"значення\"}", null);
        var state = new IncidentState(new IncidentKey(IncidentKind.TokenConflict), _workspace.Clock.Now, 3, "409", null, 0, null);
        var history = new RecordIncidentHistory(database, NullLogger<RecordIncidentHistory>.Instance);

        await new PostgresOpsLog(database).WriteAsync([record, record], CancellationToken.None);
        await history.HandleAsync(new IncidentOpened(state, _workspace.Clock.Now), CancellationToken.None);
        await history.LastWrite;

        Assert.Equal(2, await TestDatabase.CountAsync(database, "ops.log"));
        Assert.Equal(1, await TestDatabase.CountAsync(database, "ops.incidents where event = 'opened' and occurrences = 3"));
    }
}
