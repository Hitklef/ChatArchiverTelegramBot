using ChatArchiverBot.Application.Administration;
using ChatArchiverBot.Application.Archiving;
using ChatArchiverBot.Application.Chats;
using ChatArchiverBot.Application.Events;
using ChatArchiverBot.Application.Monitoring;
using ChatArchiverBot.Domain.Archive;
using ChatArchiverBot.Domain.Chats;
using ChatArchiverBot.Domain.Monitoring;
using Microsoft.Extensions.Logging.Abstractions;

namespace ChatArchiverBot.Application.Tests.Fakes;

/// <summary>Everything the scenarios need, wired with in-memory fakes.</summary>
internal sealed class Bench : IDisposable
{
    public static readonly TimeZoneInfo Kyiv = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");
    public static readonly UserId Admin = new(1);

    /// <summary>A second super administrator: the one who is told what the first one did.</summary>
    public static readonly UserId Owner = new(2);
    public static readonly UserId Stranger = new(99);
    public static readonly ChatId Chat = new(-10);
    public static readonly DateTimeOffset Start = new(2026, 12, 14, 7, 0, 0, TimeSpan.Zero);

    public Bench()
    {
        var rules = new AlertRules(
            new Dictionary<IncidentKind, TimeSpan>
            {
                [IncidentKind.DatabaseUnavailable] = TimeSpan.FromMinutes(5),
                [IncidentKind.ArchiveLagging] = TimeSpan.FromMinutes(5),
                [IncidentKind.AttachmentsLagging] = TimeSpan.FromMinutes(5),
                [IncidentKind.EventHandlerFailing] = TimeSpan.FromMinutes(5),
            },
            [TimeSpan.FromHours(1), TimeSpan.FromHours(6)]);
        Clock = new ManualClock(Start);
        BoardStore = new InMemoryBoardStore(rules);
        Signals = new ReaderSignals();
        Dispatcher = new DomainEventDispatcher(
            [new WakeReaders(Signals, Clock), new LeaveUnauthorizedChat(Gateway), Reaction, new ReportArchivingStop(Notifier, Kyiv, StopLog)],
            NullLogger<DomainEventDispatcher>.Instance);
        Desk = new IncidentDesk(BoardStore, Notifier, Dispatcher, Kyiv, Clock, NullLogger<IncidentDesk>.Instance);
        Directory = new ChatDirectory(RegistryStore);
        Administrators = new AdministratorDirectory(
            new Administrators([Admin, Owner]), AdminStore, AdminCopy, NullLogger<AdministratorDirectory>.Instance);
        Administration = new AdministerBot(Administrators, PrivateChat, Clock, NullLogger<AdministerBot>.Instance);
        Recorder = new RecordUpdates(
            Directory,
            Outbox,
            Dispatcher,
            Desk,
            new ArchivingRules(140, Kyiv),
            Administrators,
            Signals,
            Clock,
            NullLogger<RecordUpdates>.Instance);
        Presence = new ChatPresenceCheck(
            Directory, Gateway, Notifier, Kyiv, Clock, TimeSpan.FromMinutes(30), 5, NullLogger<ChatPresenceCheck>.Instance);
        Starter = new StartArchiving(Directory, Desk, Administrators);
        Watchdog = new Watchdog(Desk, Signals, Clock, TimeSpan.FromSeconds(30));
    }

    public ManualClock Clock { get; }

    public InMemoryOutbox Outbox { get; } = new();

    public InMemoryRegistryStore RegistryStore { get; } = new();

    public InMemoryBoardStore BoardStore { get; }

    public RecordingNotifier Notifier { get; } = new();

    public RecordingGateway Gateway { get; } = new();

    public RecordingReaction Reaction { get; } = new();

    public ReaderSignals Signals { get; }

    public DomainEventDispatcher Dispatcher { get; }

    public IncidentDesk Desk { get; }

    public ChatDirectory Directory { get; }

    public RecordUpdates Recorder { get; }

    public ChatPresenceCheck Presence { get; }

    public RecordingLogger<ReportArchivingStop> StopLog { get; } = new();

    public StartArchiving Starter { get; }

    public Watchdog Watchdog { get; }

    public InMemoryAdministrators AdminStore { get; } = new();

    public InMemoryAdministratorCopy AdminCopy { get; } = new();

    public RecordingPrivateChat PrivateChat { get; } = new();

    public AdministratorDirectory Administrators { get; }

    public AdministerBot Administration { get; }

    public static BotMembershipChange Added(ChatId chat, string title, UserId? by, DateTimeOffset? at = null) =>
        new(chat, title, by, "Хтось", WasMember: false, IsMember: true, at ?? Start);

    /// <summary>Removed by the administrator who added the bot, unless somebody else is named.</summary>
    public static BotMembershipChange Removed(ChatId chat, DateTimeOffset at) => RemovedBy(chat, Admin, "Адмін", at);

    public static BotMembershipChange RemovedBy(ChatId chat, UserId? by, string? name, DateTimeOffset at) =>
        new(chat, "Склад", by, name, WasMember: true, IsMember: false, at);

    public static GroupEntry Text(ChatId chat, long messageId, DateTimeOffset date, string text = "текст") =>
        new("Склад", ArchiveEntry.Message(chat, new MessageId(messageId), date, null, MessageContent.OfText(text, [])));

    public static GroupEntry Document(ChatId chat, long messageId, DateTimeOffset date, string name) =>
        new("Склад", ArchiveEntry.Message(
            chat,
            new MessageId(messageId),
            date,
            null,
            MessageContent.OfAttachment(MessageKind.Document, new AttachedFile(name, null, 10, "unique", "file-id"), null, [])));

    /// <summary>Starts with an empty registry and registers the test chat as folder "Склад".</summary>
    public async Task StartWithChatAsync()
    {
        await Starter.ExecuteAsync(CancellationToken.None);
        await Recorder.ExecuteAsync([Added(Chat, "Склад", Admin)], CancellationToken.None);
    }

    public Task RecordAsync(params IncomingUpdate[] updates) => Recorder.ExecuteAsync(updates, CancellationToken.None);

    /// <summary>Somebody writes to the bot in a private chat.</summary>
    public Task SayAsync(UserId from, string text) =>
        Administration.ExecuteAsync(new PrivateMessage(from, $"Людина {from}", text, null), CancellationToken.None);

    /// <summary>Somebody presses the button and chooses a user.</summary>
    public Task ChooseAsync(UserId from, int requestId, UserId chosen, string? name = "Олена Коваль") =>
        Administration.ExecuteAsync(
            new PrivateMessage(from, $"Людина {from}", null, new SharedUser(requestId, chosen, name)), CancellationToken.None);

    public void Dispose()
    {
        Desk.Dispose();
        Signals.Dispose();
        Administrators.Dispose();
    }
}
