using ChatArchiverBot.Application.Administration;
using ChatArchiverBot.Application.Monitoring;
using ChatArchiverBot.Domain.Chats;
using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Exceptions;

namespace ChatArchiverBot.Infrastructure.Telegram;

/// <summary>Sends an alert to every administrator, super administrators included, in a private chat with the bot.</summary>
public sealed partial class TelegramAdminNotifier : IAdminNotifier
{
    private readonly ITelegramBotClient _client;
    private readonly AdministratorDirectory _administrators;
    private readonly ILogger<TelegramAdminNotifier> _logger;

    public TelegramAdminNotifier(ITelegramBotClient client, AdministratorDirectory administrators, ILogger<TelegramAdminNotifier> logger)
    {
        _client = client;
        _administrators = administrators;
        _logger = logger;
    }

    /// <summary>True when at least one administrator received the alert; otherwise it is sent again later.</summary>
    public async Task<bool> SendAsync(string text, CancellationToken cancellationToken)
    {
        int delivered = 0;
        foreach (UserId administrator in _administrators.Current.Members)
        {
            delivered += await TrySendAsync(administrator, text, cancellationToken) ? 1 : 0;
        }

        return delivered > 0;
    }

    private async Task<bool> TrySendAsync(UserId administrator, string text, CancellationToken cancellationToken)
    {
        try
        {
            await _client.SendMessage(administrator.Value, text, cancellationToken: cancellationToken);
            return true;
        }
        catch (Exception exception) when (exception is RequestException or HttpRequestException)
        {
            // Only the kind of failure is logged: the text of an exception from the HTTP layer is not ours to trust.
            LogAlertNotDelivered(administrator.Value, exception.GetType().Name);
            return false;
        }
    }

    [LoggerMessage(EventId = 5100, EventName = "AlertNotDelivered", Level = LogLevel.Warning,
        Message = "Alert not delivered to administrator {Administrator}: {Failure}")]
    private partial void LogAlertNotDelivered(long administrator, string failure);
}
