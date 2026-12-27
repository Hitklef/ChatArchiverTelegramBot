using ChatArchiverBot.Application.Administration;
using ChatArchiverBot.Application.Chats;
using ChatArchiverBot.Infrastructure.Outbox;
using ChatArchiverBot.Infrastructure.Telegram;
using ChatArchiverBot.Infrastructure.Tests.Support;
using ChatArchiverBot.Infrastructure.Tests.Telegram;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ChatArchiverBot.Host.Tests;

/// <summary>
/// The whole service as the real process puts it together, over a folder of its own, with Bot
/// API replaced by a stand-in and no background loops: the test decides when each step runs.
/// </summary>
internal sealed class Service : IDisposable
{
    private ServiceProvider _provider;

    public Service()
    {
        Root = Path.Combine(Path.GetTempPath(), "chatarchiver-tests", Guid.NewGuid().ToString("N"));
        _provider = Build();
    }

    public string Root { get; }

    public FakeTelegram Telegram { get; } = new();

    public FixedClock Clock { get; } = new(Sample.At(14, 12, 0));

    public LogCollector Logs { get; } = new();

    /// <summary>What the database holds of the list of chats; it outlives the state folder.</summary>
    public StoredChats Backup { get; } = new();

    /// <summary>The administrators the database holds; they outlive the state folder too.</summary>
    public StoredAdministrators Administrators { get; } = new();

    public IServiceProvider Services => _provider;

    public string QueueFolder => Path.Combine(Root, "state", "outbox", "ЖК Соняшник");

    public string ArchiveFolder => Path.Combine(Root, "archive", "ЖК Соняшник");

    public string MessagesFile => Path.Combine(Root, "archive", "ЖК Соняшник", "messages", "2026-12.jsonl");

    public static Dictionary<string, string?> Settings(string root) => new()
    {
        ["Archiver:BotToken"] = FakeTelegram.Token,
        ["Archiver:Administrators:0"] = "1",
        ["Archiver:Storage:Folder"] = Path.Combine(root, "archive"),
        ["Archiver:StateRoot"] = Path.Combine(root, "state"),
        ["Archiver:Database"] = "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=1",
    };

    public static ServiceProvider Build(Dictionary<string, string?> settings, Action<IServiceCollection> replace)
    {
        var services = new ServiceCollection();
        replace(services);
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return services.AddChatArchiver(configuration).AddArchiverLoops().BuildServiceProvider();
    }

    public Task<bool> StartAsync() => _provider.GetRequiredService<StartArchiving>().ExecuteAsync(CancellationToken.None);

    /// <summary>One request to Telegram with the given updates as its answer.</summary>
    public Task<TimeSpan> PollAsync(params string[] updates)
    {
        Telegram.NextUpdates(updates);
        return PollAsync();
    }

    public Task<TimeSpan> PollAsync() => _provider.GetRequiredService<UpdatePoller>().PollOnceAsync(CancellationToken.None);

    /// <summary>One pass of the delivery; returns the lines the month file of the archive holds afterwards.</summary>
    public async Task<string[]> DeliverAsync()
    {
        await _provider.GetRequiredService<ArchiveDelivery>().RunOnceAsync(CancellationToken.None);
        return LinesOf(MessagesFile);
    }

    /// <summary>One pass of the fetching of files; returns the lines about files the archive holds afterwards.</summary>
    public async Task<string[]> FetchAsync()
    {
        await _provider.GetRequiredService<AttachmentDelivery>().RunOnceAsync(CancellationToken.None);
        return LinesOf(Path.Combine(ArchiveFolder, "attachments", "2026-12.jsonl"));
    }

    /// <summary>The process ends and lets go of its files.</summary>
    public async Task StopAsync()
    {
        await _provider.DisposeAsync();
        _provider = Build();
    }

    /// <summary>The disk of the server is replaced: the registry, the incidents and the queues are gone.</summary>
    public void LoseState() => Directory.Delete(Path.Combine(Root, "state"), recursive: true);

    /// <summary>The process dies and starts again over the same folders.</summary>
    public async Task RestartAsync()
    {
        await _provider.DisposeAsync();
        _provider = Build();
        await StartAsync();
    }

    /// <summary>Every line the chat has in its queue, delivered or not, in the order it was queued.</summary>
    public string[] MessageLines() =>
        Directory.Exists(QueueFolder)
            ? [.. Directory.EnumerateFiles(QueueFolder).Where(IsPiece).Order(StringComparer.Ordinal).SelectMany(LinesOf)]
            : [];

    /// <summary>A list of files to fetch repeats lines of its piece: it is not a piece.</summary>
    private static bool IsPiece(string path) => !path.EndsWith(".files", StringComparison.Ordinal);

    public static string[] LinesOf(string path) => File.Exists(path) ? ReadShared(path).Split('\n', StringSplitOptions.RemoveEmptyEntries) : [];

    public void Dispose()
    {
        _provider.Dispose();
        Telegram.Dispose();
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }

    /// <summary>The text of an alert as the administrator reads it, out of the request that carried it.</summary>
    public static string TextOf(string sendMessageBody)
    {
        using var body = System.Text.Json.JsonDocument.Parse(sendMessageBody);
        return body.RootElement.GetProperty("text").GetString() ?? string.Empty;
    }

    public static string ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private ServiceProvider Build() =>
        Build(
            Settings(Root),
            services => services
                .AddSingleton<TimeProvider>(Clock)
                .AddSingleton<HttpMessageHandler>(Telegram)
                .AddSingleton<IChatRegistryBackup>(Backup)
                .AddSingleton<IAdministratorStore>(Administrators)
                .AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(Logs)));
}
