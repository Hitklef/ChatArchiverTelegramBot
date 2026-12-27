using ChatArchiverBot.Application.Administration;
using ChatArchiverBot.Application.Archiving;
using ChatArchiverBot.Application.Chats;
using ChatArchiverBot.Application.Events;
using ChatArchiverBot.Application.Monitoring;
using ChatArchiverBot.Domain.Archive;
using ChatArchiverBot.Domain.Chats;
using ChatArchiverBot.Domain.Monitoring;
using ChatArchiverBot.Infrastructure.Database;
using ChatArchiverBot.Infrastructure.Files;
using ChatArchiverBot.Infrastructure.Outbox;
using ChatArchiverBot.Infrastructure.Remote;
using ChatArchiverBot.Infrastructure.Telegram;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Telegram.Bot;

namespace ChatArchiverBot.Host;

/// <summary>Puts the service together: every class is created here and nowhere else.</summary>
internal static class ArchiverServices
{
    private const int LogBacklogSize = 5000;
    private static readonly TimeSpan ConnectionLifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan LogRetryDelay = TimeSpan.FromSeconds(10);

    /// <summary>How often every archived chat is asked about: a deleted chat sends no update.</summary>
    private static readonly TimeSpan PresenceCheckPeriod = TimeSpan.FromMinutes(30);

    /// <summary>The updates of one request wait for at most this many answers about chats.</summary>
    private const int PresenceChecksPerPoll = 5;

    private static readonly int[] DefaultReminderHours = [1, 6];

    /// <summary>The files of messages go over a connection of their own: a long file does not hold the lines up.</summary>
    private const string ForAttachments = "attachments";

    private static readonly IncidentKind[] KindsThatMayPass =
    [
        IncidentKind.TelegramUnreachable,
        IncidentKind.DatabaseUnavailable,
        IncidentKind.ArchiveLagging,
        IncidentKind.AttachmentsLagging,
        IncidentKind.EventHandlerFailing,
    ];

    public static IServiceCollection AddChatArchiver(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<ArchiverOptions>().Bind(configuration.GetSection(ArchiverOptions.Section)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<ArchiverOptions>, ArchiverOptionsValidator>();
        services.TryAddSingleton(TimeProvider.System);
        return services.AddSettings().AddFiles().AddTelegram().AddDatabase().AddScenarios();
    }

    /// <summary>The long-lived tasks. Left out when the process only applies migrations.</summary>
    public static IServiceCollection AddArchiverLoops(this IServiceCollection services)
    {
        services.AddSingleton<ArchiverLoops>();
        services.AddLoop(provider => provider.GetRequiredService<ArchiverLoops>().PollAsync);
        services.AddLoop(provider => provider.GetRequiredService<ArchiverLoops>().WatchAsync);
        services.AddLoop(provider => stop => provider.GetRequiredService<ArchiverLoops>().FollowAsync(
            provider.GetRequiredService<ArchiveDelivery>(), provider.GetRequiredService<ReaderSignals>().Archive, stop));
        services.AddLoop(provider => stop => provider.GetRequiredService<ArchiverLoops>().FollowAsync(
            provider.GetRequiredService<DatabaseCopier>(), provider.GetRequiredService<ReaderSignals>().Database, stop));
        services.AddLoop(provider => stop => provider.GetRequiredService<ArchiverLoops>().FollowAsync(
            provider.GetRequiredService<AttachmentDelivery>(), provider.GetRequiredService<ReaderSignals>().Attachments, stop));
        services.AddLoop(provider => stop => ArchiverLoops.PumpAsync(provider.GetRequiredService<OpsLogPump>(), stop));
        return services;
    }

    private static void AddLoop(this IServiceCollection services, Func<IServiceProvider, Func<CancellationToken, Task>> loop) =>
        services.AddSingleton<IHostedService>(provider => new BackgroundLoop(loop(provider)));

    private static ArchiverOptions Options(IServiceProvider provider) => provider.GetRequiredService<IOptions<ArchiverOptions>>().Value;

    private static IServiceCollection AddSettings(this IServiceCollection services) =>
        services
            .AddSingleton(provider => TimeZoneInfo.FindSystemTimeZoneById(Options(provider).TimeZone))
            .AddSingleton(provider => new Administrators(Options(provider).Administrators.Select(id => new UserId(id))))
            .AddSingleton<AdministratorDirectory>()
            .AddSingleton<AdministerBot>()
            .AddSingleton(provider => new ArchivingRules(Options(provider).FolderNameBytes, provider.GetRequiredService<TimeZoneInfo>()))
            .AddSingleton(provider => AlertRulesOf(Options(provider)));

    private static AlertRules AlertRulesOf(ArchiverOptions options)
    {
        var threshold = TimeSpan.FromMinutes(options.AlertAfterMinutes);
        return new AlertRules(
            KindsThatMayPass.ToDictionary(kind => kind, _ => threshold),
            [.. RemindersOf(options).Select(hours => TimeSpan.FromHours(hours))]);
    }

    private static IList<int> RemindersOf(ArchiverOptions options) => options.ReminderHours.Count > 0 ? options.ReminderHours : DefaultReminderHours;

    private static IServiceCollection AddFiles(this IServiceCollection services) =>
        services
            .AddSingleton(provider => new StateLayout(Options(provider).StateRoot))
            .AddSingleton<IChatRegistryStore, ChatRegistryFile>()
            .AddSingleton<IIncidentBoardStore, IncidentBoardFile>()
            .AddSingleton<IAdministratorCopy, AdministratorsFile>()
            .AddSingleton<FileOutbox>()
            .AddSingleton<IOutbox>(provider => provider.GetRequiredService<FileOutbox>())
            .AddSingleton(provider => RemoteArchiveOf(Options(provider).Storage))
            .AddSingleton<ArchiveDelivery>()
            .AddKeyedSingleton(ForAttachments, (provider, _) => RemoteArchiveOf(Options(provider).Storage))
            .AddSingleton(provider => new AttachmentDelivery(
                provider.GetRequiredService<FileOutbox>(),
                provider.GetRequiredKeyedService<IRemoteArchive>(ForAttachments),
                provider.GetRequiredService<IAttachmentSource>(),
                provider.GetRequiredService<IAdminNotifier>(),
                provider.GetRequiredService<StateLayout>(),
                provider.GetRequiredService<TimeProvider>(),
                provider.GetRequiredService<ILogger<AttachmentDelivery>>()));

    /// <summary>The settings are checked at start: exactly one of the two targets is named.</summary>
    private static IRemoteArchive RemoteArchiveOf(StorageOptions storage) =>
        storage.Host.Length > 0
            ? new SftpArchive(new SftpSettings(storage.Host, storage.Port, storage.User, storage.Password, storage.PrivateKeyFile, storage.HostKeyFingerprint, storage.Root))
            : new FolderArchive(storage.Folder);

    /// <summary>
    /// One long-lived HTTP client whose connections are renewed. The client factory is not used on
    /// purpose: it logs request addresses, and the address of a Bot API request contains the token.
    /// </summary>
    private static IServiceCollection AddTelegram(this IServiceCollection services)
    {
        services.TryAddSingleton<HttpMessageHandler>(_ => new SocketsHttpHandler { PooledConnectionLifetime = ConnectionLifetime });
        return services
            .AddSingleton(provider => new HttpClient(provider.GetRequiredService<HttpMessageHandler>(), disposeHandler: false))
            .AddSingleton<ITelegramBotClient>(provider => new TelegramBotClient(
                new TelegramBotClientOptions(Options(provider).BotToken) { RetryCount = 0 }, provider.GetRequiredService<HttpClient>()))
            .AddSingleton<IChatGateway, TelegramChatGateway>()
            .AddSingleton<IAdminNotifier, TelegramAdminNotifier>()
            .AddSingleton<IPrivateChat, TelegramPrivateChat>()
            .AddSingleton<IAttachmentSource, TelegramAttachments>()
            .AddSingleton<UpdatePoller>();
    }

    private static IServiceCollection AddDatabase(this IServiceCollection services)
    {
        services.TryAddSingleton<IChatRegistryBackup, DatabaseChatBackup>();
        services.TryAddSingleton<IAdministratorStore, PostgresAdministrators>();
        return services
            .AddSingleton(provider => NpgsqlDataSource.Create(Options(provider).Database))
            .AddSingleton<Migrator>()
            .AddSingleton<DatabaseCopier>()
            .AddSingleton(new LogBacklog(LogBacklogSize))
            .AddSingleton<ILoggerProvider, DatabaseLoggerProvider>()
            .AddSingleton<IOpsLogStore, PostgresOpsLog>()
            .AddSingleton(provider => new OpsLogPump(
                provider.GetRequiredService<LogBacklog>(),
                provider.GetRequiredService<IOpsLogStore>(),
                provider.GetRequiredService<TimeProvider>(),
                LogRetryDelay));
    }

    private static IServiceCollection AddScenarios(this IServiceCollection services) =>
        services
            .AddSingleton<ReaderSignals>()
            .AddSingleton<IEventReaction, WakeReaders>()
            .AddSingleton<IEventReaction, LeaveUnauthorizedChat>()
            .AddSingleton<IEventReaction, LogDomainEvents>()
            .AddSingleton<IEventReaction, ReportArchivingStop>()
            .AddSingleton<IEventReaction, RecordIncidentHistory>()
            .AddSingleton<DomainEventDispatcher>()
            .AddSingleton<IncidentDesk>()
            .AddSingleton<ChatDirectory>()
            .AddSingleton<RecordUpdates>()
            .AddSingleton(provider => new ChatPresenceCheck(
                provider.GetRequiredService<ChatDirectory>(),
                provider.GetRequiredService<IChatGateway>(),
                provider.GetRequiredService<IAdminNotifier>(),
                provider.GetRequiredService<TimeZoneInfo>(),
                provider.GetRequiredService<TimeProvider>(),
                PresenceCheckPeriod,
                PresenceChecksPerPoll,
                provider.GetRequiredService<ILogger<ChatPresenceCheck>>()))
            .AddSingleton<StartArchiving>()
            .AddSingleton(provider => new Watchdog(
                provider.GetRequiredService<IncidentDesk>(),
                provider.GetRequiredService<ReaderSignals>(),
                provider.GetRequiredService<TimeProvider>(),
                TimeSpan.FromSeconds(Options(provider).LagToleranceSeconds)));
}
