using ChatArchiverBot.Application.Chats;
using ChatArchiverBot.Domain.Chats;
using ChatArchiverBot.Domain.Monitoring;
using ChatArchiverBot.Infrastructure.Files;
using ChatArchiverBot.Infrastructure.Tests.Support;

namespace ChatArchiverBot.Infrastructure.Tests.Files;

public sealed class StateFilesTests : IDisposable
{
    private static readonly Administrators Admins = new([new UserId(1)]);
    private readonly Workspace _workspace = new();

    public void Dispose() => _workspace.Dispose();

    [Fact]
    public async Task Registry_is_read_back_as_it_was_saved()
    {
        var store = _workspace.RegistryStore();
        ChatRegistry registry = await store.LoadAsync(CancellationToken.None);
        registry.Register(new BotAddition(new ChatId(-5), "ЖК Соняшник", new UserId(1), Sample.At(14, 9, 0)), Admins, 140);
        registry.Migrate(new ChatId(-5), Sample.Chat);

        await store.SaveAsync(registry, CancellationToken.None);
        ChatRegistry loaded = await store.LoadAsync(CancellationToken.None);

        Assert.Equal(registry.Chats.Select(chat => chat.ToState()), loaded.Chats.Select(chat => chat.ToState()), StateComparer.Instance);
        Assert.Equal(Sample.Chat, loaded.Find(new ChatId(-5))?.ToState().ChatId);
    }

    [Fact]
    public async Task Registry_is_saved_whole_and_leaves_no_temporary_file()
    {
        var store = _workspace.RegistryStore();
        ChatRegistry registry = await store.LoadAsync(CancellationToken.None);
        registry.Register(new BotAddition(Sample.Chat, "ЖК Соняшник", new UserId(1), Sample.At(14, 9, 0)), Admins, 140);

        await store.SaveAsync(registry, CancellationToken.None);

        Assert.Empty(Directory.EnumerateFiles(_workspace.Root, "*.tmp", SearchOption.AllDirectories));
        Assert.Contains("ЖК Соняшник", await File.ReadAllTextAsync(_workspace.Layout.RegistryFile, CancellationToken.None), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{\"chats\":[{\"folder\":\"..\"")]
    [InlineData("{\"version\":1}")]
    [InlineData("{\"version\":1,\"chats\":[{\"folder\":\"..\\\\..\\\\etc\",\"chat_id\":-1,\"previous_chat_ids\":[],\"title\":\"x\",\"added_by\":1,\"added_at\":\"2026-12-14T07:00:00Z\",\"active\":true}]}")]
    public async Task Damaged_registry_is_reported_and_kept_as_a_copy(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_workspace.Layout.RegistryFile)!);
        await File.WriteAllTextAsync(_workspace.Layout.RegistryFile, content, CancellationToken.None);
        var store = _workspace.RegistryStore();

        await Assert.ThrowsAsync<RegistryCorruptedException>(() => store.LoadAsync(CancellationToken.None));

        string copy = Assert.Single(Directory.EnumerateFiles(Path.GetDirectoryName(_workspace.Layout.RegistryFile)!, "chats.json.bad-*"));
        Assert.Equal(content, await File.ReadAllTextAsync(copy, CancellationToken.None));
        Assert.Equal(content, await File.ReadAllTextAsync(_workspace.Layout.RegistryFile, CancellationToken.None));
    }

    [Fact]
    public async Task Incident_board_is_read_back_as_it_was_saved()
    {
        var store = new IncidentBoardFile(_workspace.Layout, _workspace.Rules);
        IncidentBoard board = await store.LoadAsync(CancellationToken.None);
        DateTimeOffset now = _workspace.Clock.Now;
        board.Report(new IncidentKey(IncidentKind.UnregisteredChat, "-77"), "чат без реєстрації", now);
        board.Report(new IncidentKey(IncidentKind.TokenConflict), "409", now);
        board.MarkAnnounced(board.CollectDue(now)[0], now);

        await store.SaveAsync(board, CancellationToken.None);
        IncidentBoard loaded = await store.LoadAsync(CancellationToken.None);

        Assert.Equal(board.Incidents.Select(incident => incident.ToState()), loaded.Incidents.Select(incident => incident.ToState()));
    }

    [Fact]
    public async Task Damaged_incident_board_starts_empty()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_workspace.Layout.IncidentsFile)!);
        await File.WriteAllTextAsync(_workspace.Layout.IncidentsFile, "{\"incidents\":[{", CancellationToken.None);

        IncidentBoard board = await new IncidentBoardFile(_workspace.Layout, _workspace.Rules).LoadAsync(CancellationToken.None);

        Assert.Empty(board.Incidents);
    }

    [Fact]
    public async Task New_installation_has_no_chats_in_either_place_and_starts_empty()
    {
        ChatRegistry registry = await _workspace.RegistryStore().LoadAsync(CancellationToken.None);

        Assert.Empty(registry.Chats);
    }

    [Fact]
    public async Task Lost_registry_file_is_restored_from_the_copy_with_the_same_folders()
    {
        var chat = new ArchivedChatState(Sample.Folder, Sample.Chat, [new ChatId(-5)], "ЖК Соняшник", new UserId(1), Sample.At(14, 9, 0), true);
        var stopped = new ArchivedChatState(FolderName.From("Склад", 140), new ChatId(-7), [], "Склад", new UserId(1), Sample.At(14, 9, 1), false);
        _workspace.Backup.Chats.AddRange([chat, stopped]);

        ChatRegistry registry = await _workspace.RegistryStore().LoadAsync(CancellationToken.None);

        Assert.Equal([chat, stopped], registry.Chats.Select(restored => restored.ToState()), StateComparer.Instance);
        Assert.Equal(Sample.Folder, registry.Find(new ChatId(-5))?.Folder);
        Assert.Null(registry.FindActive(new ChatId(-7)));
    }

    [Fact]
    public async Task Registry_file_that_exists_is_never_replaced_by_the_copy()
    {
        ChatRegistryFile store = _workspace.RegistryStore();
        await store.SaveAsync(await store.LoadAsync(CancellationToken.None), CancellationToken.None);
        _workspace.Backup.Chats.Add(new ArchivedChatState(Sample.Folder, Sample.Chat, [], "ЖК Соняшник", new UserId(1), Sample.At(14, 9, 0), true));
        _workspace.Backup.IsDown = true;

        ChatRegistry registry = await store.LoadAsync(CancellationToken.None);

        Assert.Empty(registry.Chats);
        Assert.Equal(1, _workspace.Backup.Reads);
    }

    [Fact]
    public async Task Lost_registry_file_with_the_copy_out_of_reach_is_not_an_empty_registry()
    {
        _workspace.Backup.IsDown = true;

        await Assert.ThrowsAsync<RegistryUnavailableException>(() => _workspace.RegistryStore().LoadAsync(CancellationToken.None));

        Assert.False(File.Exists(_workspace.Layout.RegistryFile));
    }

    private sealed class StateComparer : IEqualityComparer<ArchivedChatState>
    {
        public static readonly StateComparer Instance = new();

        public bool Equals(ArchivedChatState? x, ArchivedChatState? y) =>
            x is not null
            && y is not null
            && x with { PreviousChatIds = [] } == y with { PreviousChatIds = [] }
            && x.PreviousChatIds.SequenceEqual(y.PreviousChatIds);

        public int GetHashCode(ArchivedChatState obj) => obj.ChatId.GetHashCode();
    }
}
