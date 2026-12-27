using System.Globalization;
using System.Security.Cryptography;
using ChatArchiverBot.Domain.Chats;
using Microsoft.Extensions.Logging;

namespace ChatArchiverBot.Application.Administration;

/// <summary>
/// The commands of administrators in a private chat with the bot: who the administrators are, add
/// one, remove one. Anybody else gets no answer at all. Whatever goes wrong here stays here:
/// archiving never waits for a command and never fails because of one.
/// </summary>
public sealed partial class AdministerBot
{
    private const int NameLimit = 64;
    private static readonly TimeSpan ChoiceLifetime = TimeSpan.FromMinutes(10);

    private readonly AdministratorDirectory _administrators;
    private readonly IPrivateChat _chat;
    private readonly TimeProvider _clock;
    private readonly ILogger<AdministerBot> _logger;
    private readonly Dictionary<UserId, PendingChoice> _pending = [];

    public AdministerBot(AdministratorDirectory administrators, IPrivateChat chat, TimeProvider clock, ILogger<AdministerBot> logger)
    {
        _administrators = administrators;
        _chat = chat;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>Never throws, except when the service is stopping.</summary>
    public async Task ExecuteAsync(PrivateMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (!_administrators.Current.Contains(message.From))
        {
            // A stranger learns nothing, not even that somebody listens.
            return;
        }

        try
        {
            await HandleAsync(message, cancellationToken);
        }
#pragma warning disable CA1031 // A command that fails, whatever the reason, must not keep the batch it came in from being confirmed.
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            // Only the kind of failure: the exception may quote what the person wrote.
            LogCommandFailed(message.From.Value, exception.GetType().Name);
        }
    }

    private Task HandleAsync(PrivateMessage message, CancellationToken cancellationToken)
    {
        if (message.Shared is { } shared)
        {
            return ChooseAsync(message, shared, cancellationToken);
        }

        string[] words = (message.Text ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return CommandOf(words) switch
        {
            "/ADMINS" => ListAsync(message.From, cancellationToken),
            "/ADDADMIN" => AddAsync(message, words[1..], cancellationToken),
            "/DELADMIN" => RemoveAsync(message, words[1..], cancellationToken),
            _ => _chat.SendAsync(message.From, AdminTexts.Help, cancellationToken),
        };
    }

    /// <summary>The command without the name of the bot that Telegram may add after it.</summary>
    private static string CommandOf(string[] words) =>
        words.Length == 0 ? string.Empty : words[0].Split('@')[0].ToUpperInvariant();

    private Task AddAsync(PrivateMessage message, string[] arguments, CancellationToken cancellationToken)
    {
        if (arguments.Length == 0)
        {
            return AskForUserAsync(message.From, cancellationToken);
        }

        return IdOf(arguments[0]) is { } candidate
            ? AddKnownAsync(message, candidate, string.Join(' ', arguments[1..]), cancellationToken)
            : _chat.SendAsync(message.From, AdminTexts.AddUsage, cancellationToken);
    }

    /// <summary>One message cannot hold a long list, so it comes in as many as it takes.</summary>
    private async Task ListAsync(UserId administrator, CancellationToken cancellationToken)
    {
        foreach (string part in AdminTexts.List(_administrators.Current.Visible))
        {
            await _chat.SendAsync(administrator, part, cancellationToken);
        }
    }

    /// <summary>
    /// The number of a request is not a counter: after a restart a counter would give out the numbers of
    /// buttons that still hang in somebody's chat, and an old button would answer a new request.
    /// </summary>
    private Task<bool> AskForUserAsync(UserId administrator, CancellationToken cancellationToken)
    {
        int request = RandomNumberGenerator.GetInt32(1, int.MaxValue);
        _pending[administrator] = new PendingChoice(request, _clock.GetUtcNow() + ChoiceLifetime);
        return _chat.AskForUserAsync(administrator, AdminTexts.ChooseUser, AdminTexts.ChooseButton, request, cancellationToken);
    }

    /// <summary>A choice counts once, and only as the answer to the request this administrator was last given.</summary>
    private Task ChooseAsync(PrivateMessage message, SharedUser shared, CancellationToken cancellationToken)
    {
        bool isAwaited = _pending.TryGetValue(message.From, out PendingChoice? pending)
            && pending.RequestId == shared.RequestId
            && pending.ExpiresAt >= _clock.GetUtcNow();
        if (!isAwaited)
        {
            // A choice from an older button leaves the newer request waiting.
            return _chat.SendAsync(message.From, AdminTexts.ChoiceExpired, cancellationToken);
        }

        _pending.Remove(message.From);
        return AddKnownAsync(message, shared.Id, shared.Name, cancellationToken);
    }

    private async Task AddKnownAsync(PrivateMessage message, UserId candidate, string? name, CancellationToken cancellationToken)
    {
        var administrator = new Administrator(candidate, NameOf(name, candidate), message.From, _clock.GetUtcNow());
        AdditionOutcome outcome = await _administrators.AddAsync(message.From, administrator, cancellationToken);
        if (outcome != AdditionOutcome.Added)
        {
            await _chat.SendAsync(message.From, AdminTexts.Of(outcome), cancellationToken);
            return;
        }

        LogAdded(candidate.Value, message.From.Value);
        // The answer first: the change is in force, and the greeting may take its time.
        await _chat.SendAsync(message.From, AdminTexts.Added(administrator), cancellationToken);
        if (!await _chat.SendAsync(candidate, AdminTexts.Welcome, cancellationToken))
        {
            await _chat.SendAsync(message.From, AdminTexts.NotGreeted, cancellationToken);
        }

        await TellSuperAsync(message.From, AdminTexts.AddedNotice(administrator, message), cancellationToken);
    }

    private Task RemoveAsync(PrivateMessage message, string[] arguments, CancellationToken cancellationToken) =>
        arguments.Length > 0 && IdOf(arguments[0]) is { } target
            ? RemoveKnownAsync(message, target, cancellationToken)
            : _chat.SendAsync(message.From, AdminTexts.RemoveUsage, cancellationToken);

    private async Task RemoveKnownAsync(PrivateMessage message, UserId target, CancellationToken cancellationToken)
    {
        Removal removal = await _administrators.RemoveAsync(message.From, target, _clock.GetUtcNow(), cancellationToken);
        if (removal.Removed is not { } removed)
        {
            await _chat.SendAsync(message.From, AdminTexts.Of(removal.Outcome), cancellationToken);
            return;
        }

        LogRemoved(target.Value, message.From.Value);
        await _chat.SendAsync(message.From, AdminTexts.Removed(removed), cancellationToken);
        await TellSuperAsync(message.From, AdminTexts.RemovedNotice(removed, message), cancellationToken);
    }

    /// <summary>Only the super administrators: to anybody else the notice would name one of them when it is their doing.</summary>
    private async Task TellSuperAsync(UserId actor, string notice, CancellationToken cancellationToken)
    {
        foreach (UserId super in _administrators.Current.Super.Where(super => super != actor))
        {
            await _chat.SendAsync(super, notice, cancellationToken);
        }
    }

    private static UserId? IdOf(string text) =>
        long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out long id) ? new UserId(id) : null;

    /// <summary>One short line: the name goes into lists and notices as it is.</summary>
    private static string NameOf(string? given, UserId id)
    {
        string name = string.Join(' ', (given ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return name.Length == 0 ? $"ID {id}" : name[..Math.Min(name.Length, NameLimit)];
    }

    [LoggerMessage(EventId = 1510, EventName = "AdministratorAdded", Level = LogLevel.Information,
        Message = "Administrator {Administrator} was added by {By}")]
    private partial void LogAdded(long administrator, long by);

    [LoggerMessage(EventId = 1511, EventName = "AdministratorRemoved", Level = LogLevel.Information,
        Message = "Administrator {Administrator} was removed by {By}")]
    private partial void LogRemoved(long administrator, long by);

    [LoggerMessage(EventId = 1512, EventName = "AdminCommandFailed", Level = LogLevel.Error,
        Message = "A command of administrator {Administrator} failed: {Failure}")]
    private partial void LogCommandFailed(long administrator, string failure);
}
