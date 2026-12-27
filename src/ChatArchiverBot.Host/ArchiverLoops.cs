using ChatArchiverBot.Application.Administration;
using ChatArchiverBot.Application.Archiving;
using ChatArchiverBot.Application.Chats;
using ChatArchiverBot.Application.Events;
using ChatArchiverBot.Application.Monitoring;
using ChatArchiverBot.Infrastructure.Database;
using ChatArchiverBot.Infrastructure.Telegram;
using Microsoft.Extensions.Logging;

namespace ChatArchiverBot.Host;

/// <summary>The long-lived tasks of the service: what each one does until the service stops.</summary>
internal sealed partial class ArchiverLoops
{
    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    private readonly StartArchiving _start;
    private readonly UpdatePoller _poller;
    private readonly Watchdog _watchdog;
    private readonly AdministratorDirectory _administrators;
    private readonly TimeProvider _clock;
    private readonly ILoggerFactory _loggers;
    private readonly ILogger<ArchiverLoops> _logger;

    public ArchiverLoops(
        StartArchiving start, UpdatePoller poller, Watchdog watchdog, AdministratorDirectory administrators, TimeProvider clock, ILoggerFactory loggers)
    {
        _start = start;
        _poller = poller;
        _watchdog = watchdog;
        _administrators = administrators;
        _clock = clock;
        _loggers = loggers;
        _logger = loggers.CreateLogger<ArchiverLoops>();
    }

    /// <summary>With a damaged registry no update is asked for: Telegram keeps them until the registry is repaired.</summary>
    public async Task PollAsync(CancellationToken cancellationToken)
    {
        if (!await StartAsync(cancellationToken))
        {
            LogNotArchiving();
            return;
        }

        LogArchiving();
        await _poller.RunAsync(cancellationToken);
    }

    /// <summary>A registry that is not known now is asked for again: starting without it would drop the messages of every chat.</summary>
    private async Task<bool> StartAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            try
            {
                return await _start.ExecuteAsync(cancellationToken);
            }
            catch (RegistryUnavailableException)
            {
                LogWaitingForRegistry();
                await Task.Delay(Minute, _clock, cancellationToken);
            }
        }
    }

    public Task FollowAsync(IArchiveReader reader, ReaderSignal signal, CancellationToken cancellationToken) =>
        new ReaderLoop(reader, signal, Minute, _clock, _loggers.CreateLogger<ReaderLoop>()).RunAsync(cancellationToken);

    public static Task PumpAsync(OpsLogPump pump, CancellationToken cancellationToken) => pump.RunAsync(cancellationToken);

    /// <summary>Once a minute: sends what is due from the incident board, looks whether the readers keep up, and reads the administrators again.</summary>
    public async Task WatchAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            await WatchOnceAsync(cancellationToken);
            await Task.Delay(Minute, _clock, cancellationToken);
        }
    }

    private async Task WatchOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _watchdog.RunOnceAsync(cancellationToken);

            // A change made in the database itself, or while it was away, reaches the bot within this minute.
            await _administrators.RefreshAsync(cancellationToken);
        }
#pragma warning disable CA1031 // The watchdog is what reports failures; one failed round must not be its last.
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            LogWatchFailed(exception);
        }
    }

    [LoggerMessage(EventId = 6002, EventName = "WatchFailed", Level = LogLevel.Error, Message = "A round of the watchdog failed")]
    private partial void LogWatchFailed(Exception exception);

    [LoggerMessage(EventId = 6000, EventName = "Archiving", Level = LogLevel.Information, Message = "Archiving started")]
    private partial void LogArchiving();

    [LoggerMessage(EventId = 6001, EventName = "NotArchiving", Level = LogLevel.Critical,
        Message = "The registry of chats is damaged: no updates are taken until it is repaired and the service restarted")]
    private partial void LogNotArchiving();

    [LoggerMessage(EventId = 6003, EventName = "WaitingForRegistry", Level = LogLevel.Critical,
        Message = "The registry file is missing and its copy in the database cannot be read: no updates are taken, the next try is in a minute")]
    private partial void LogWaitingForRegistry();
}
