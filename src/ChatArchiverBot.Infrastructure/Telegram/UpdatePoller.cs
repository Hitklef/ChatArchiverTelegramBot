using System.Globalization;
using ChatArchiverBot.Application.Administration;
using ChatArchiverBot.Application.Archiving;
using ChatArchiverBot.Application.Chats;
using ChatArchiverBot.Application.Monitoring;
using ChatArchiverBot.Domain.Monitoring;
using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace ChatArchiverBot.Infrastructure.Telegram;

/// <summary>
/// Asks Telegram for updates and hands each batch to the archive. The next request confirms the
/// previous batch, so it is sent only after that batch is on disk: a batch that could not be
/// written is asked for again.
/// </summary>
public sealed partial class UpdatePoller
{
    private const int Conflict = 409;
    private const int TooManyRequests = 429;
    private const int BatchLimit = 100;
    private const int LongPollSeconds = 50;
    private const int DefaultRetrySeconds = 5;

    private static readonly UpdateType[] Wanted = [UpdateType.Message, UpdateType.EditedMessage, UpdateType.MyChatMember];
    private static readonly TimeSpan FirstPause = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan LongestPause = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan ConflictQuietPeriod = TimeSpan.FromMinutes(10);
    private static readonly IncidentKey TokenConflict = new(IncidentKind.TokenConflict);
    private static readonly IncidentKey Unreachable = new(IncidentKind.TelegramUnreachable);
    private static readonly IncidentKey WriteFailed = new(IncidentKind.DiskWriteFailed);

    private readonly ITelegramBotClient _client;
    private readonly RecordUpdates _recorder;
    private readonly AdministerBot _administration;
    private readonly ChatPresenceCheck _presence;
    private readonly IncidentDesk _incidents;
    private readonly TimeProvider _clock;
    private readonly ILogger<UpdatePoller> _logger;
    private int? _offset;
    private DateTimeOffset? _conflictSeenAt;
    private TimeSpan _pause = TimeSpan.Zero;

    public UpdatePoller(
        ITelegramBotClient client,
        RecordUpdates recorder,
        AdministerBot administration,
        ChatPresenceCheck presence,
        IncidentDesk incidents,
        TimeProvider clock,
        ILogger<UpdatePoller> logger)
    {
        _client = client;
        _recorder = recorder;
        _administration = administration;
        _presence = presence;
        _incidents = incidents;
        _clock = clock;
        _logger = logger;
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            TimeSpan pause = await PollOnceAsync(cancellationToken);
            await Task.Delay(pause, _clock, cancellationToken);
        }
    }

    /// <summary>One request and the writing of its batch. Returns how long to wait before the next one.</summary>
    public async Task<TimeSpan> PollOnceAsync(CancellationToken cancellationToken)
    {
        Fetched fetched = await FetchAsync(cancellationToken);
        if (fetched.Updates is not { } updates)
        {
            return fetched.Pause;
        }

        // First what is due: an alert about a silence that lasted could not be sent while it lasted.
        await _incidents.AnnounceDueAsync(cancellationToken);
        await _incidents.ClearAsync(Unreachable, cancellationToken);
        await ClearConflictWhenQuietAsync(cancellationToken);
        return await RecordAsync(updates, cancellationToken);
    }

    private async Task<Fetched> FetchAsync(CancellationToken cancellationToken)
    {
        try
        {
            Update[] updates = await _client.GetUpdates(_offset, BatchLimit, LongPollSeconds, Wanted, cancellationToken);
            return new Fetched(updates, TimeSpan.Zero);
        }
        catch (ApiRequestException exception) when (exception.ErrorCode == Conflict)
        {
            // Someone else asks for updates with the same token: the archive is losing messages right now.
            _conflictSeenAt = _clock.GetUtcNow();
            await _incidents.ReportAsync(TokenConflict, "409", cancellationToken);
            return new Fetched(null, LongestPause);
        }
        catch (ApiRequestException exception) when (exception.ErrorCode == TooManyRequests)
        {
            return new Fetched(null, TimeSpan.FromSeconds(exception.Parameters?.RetryAfter ?? DefaultRetrySeconds));
        }
        catch (Exception exception) when (IsNetworkFailure(exception, cancellationToken))
        {
            // Only the kind of failure: the text of an exception from the HTTP layer is not ours to trust with the token.
            string failure = FailureOf(exception);
            LogTelegramUnreachable(failure);
            await _incidents.ReportAsync(Unreachable, failure, cancellationToken);
            return new Fetched(null, NextPause());
        }
    }

    /// <summary>
    /// Two processes with one token take turns: each gets an answer, then a conflict. One answer is
    /// therefore no sign that the other process is gone; only a quiet stretch is.
    /// </summary>
    private async Task ClearConflictWhenQuietAsync(CancellationToken cancellationToken)
    {
        if (_conflictSeenAt is { } seenAt && _clock.GetUtcNow() - seenAt < ConflictQuietPeriod)
        {
            return;
        }

        _conflictSeenAt = null;
        await _incidents.ClearAsync(TokenConflict, cancellationToken);
    }

    /// <summary>The kind of failure and, when Telegram answered with an error, its number: never the text of the request.</summary>
    private static string FailureOf(Exception exception) =>
        exception is ApiRequestException refused
            ? string.Create(CultureInfo.InvariantCulture, $"{nameof(ApiRequestException)} {refused.ErrorCode}")
            : exception.GetType().Name;

    private static bool IsNetworkFailure(Exception exception, CancellationToken cancellationToken) =>
        !cancellationToken.IsCancellationRequested
        && exception is RequestException or HttpRequestException or OperationCanceledException or IOException;

    private async Task<TimeSpan> RecordAsync(Update[] updates, CancellationToken cancellationToken)
    {
        // Chats found gone travel with the updates: one path writes the archive and changes the registry.
        IncomingUpdate[] incoming =
        [
            .. updates.Select(UpdateConverter.Convert).OfType<IncomingUpdate>(),
            .. await _presence.DueAsync(cancellationToken),
        ];
        if (updates.Length + incoming.Length == 0)
        {
            return Rested();
        }

        try
        {
            await _recorder.ExecuteAsync(incoming, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogBatchNotWritten(exception, updates.Length);
            await _incidents.ReportAsync(WriteFailed, exception.GetType().Name, cancellationToken);
            return NextPause();
        }

        // The archive first, the commands after it: a command cannot fail the batch, it answers for itself.
        foreach (PrivateMessage command in incoming.OfType<PrivateMessage>())
        {
            await _administration.ExecuteAsync(command, cancellationToken);
        }

        // Only an answer of Telegram moves the position: a batch made of findings alone confirms nothing.
        _offset = updates.Length > 0 ? updates[^1].Id + 1 : _offset;
        await _incidents.ClearAsync(WriteFailed, cancellationToken);
        return Rested();
    }

    private TimeSpan Rested()
    {
        _pause = TimeSpan.Zero;
        return _pause;
    }

    private TimeSpan NextPause()
    {
        TimeSpan doubled = _pause == TimeSpan.Zero ? FirstPause : _pause * 2;
        _pause = doubled < LongestPause ? doubled : LongestPause;
        return _pause;
    }

    [LoggerMessage(EventId = 5000, EventName = "TelegramUnreachable", Level = LogLevel.Warning, Message = "Telegram does not answer: {Failure}")]
    private partial void LogTelegramUnreachable(string failure);

    [LoggerMessage(EventId = 5001, EventName = "BatchNotWritten", Level = LogLevel.Error,
        Message = "A batch of {Count} updates is not written and will be asked for again")]
    private partial void LogBatchNotWritten(Exception exception, int count);

    private readonly record struct Fetched(Update[]? Updates, TimeSpan Pause);
}
