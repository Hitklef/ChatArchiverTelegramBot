using ChatArchiverBot.Application.Administration;
using ChatArchiverBot.Domain.Chats;
using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types.ReplyMarkups;

namespace ChatArchiverBot.Infrastructure.Telegram;

/// <summary>The private chat of the bot with one person.</summary>
public sealed partial class TelegramPrivateChat : IPrivateChat
{
    private readonly ITelegramBotClient _client;
    private readonly ILogger<TelegramPrivateChat> _logger;

    public TelegramPrivateChat(ITelegramBotClient client, ILogger<TelegramPrivateChat> logger)
    {
        _client = client;
        _logger = logger;
    }

    /// <summary>A plain answer also takes away the button of an earlier request.</summary>
    public Task<bool> SendAsync(UserId person, string text, CancellationToken cancellationToken) =>
        TrySendAsync(person, text, new ReplyKeyboardRemove(), cancellationToken);

    public Task<bool> AskForUserAsync(UserId person, string text, string button, int requestId, CancellationToken cancellationToken)
    {
        var request = new KeyboardButtonRequestUsers(requestId) { UserIsBot = false, MaxQuantity = 1, RequestName = true, RequestUsername = true };
        var keyboard = new ReplyKeyboardMarkup(new KeyboardButton(button) { RequestUsers = request })
        {
            ResizeKeyboard = true,
            OneTimeKeyboard = true,
        };
        return TrySendAsync(person, text, keyboard, cancellationToken);
    }

    private async Task<bool> TrySendAsync(UserId person, string text, ReplyMarkup markup, CancellationToken cancellationToken)
    {
        try
        {
            await _client.SendMessage(person.Value, text, replyMarkup: markup, cancellationToken: cancellationToken);
            return true;
        }
        catch (Exception exception) when (exception is RequestException or HttpRequestException)
        {
            // Only the kind of failure is logged: the text of an exception from the HTTP layer is not ours to trust.
            LogNotDelivered(person.Value, exception.GetType().Name);
            return false;
        }
    }

    [LoggerMessage(EventId = 5200, EventName = "PrivateMessageNotDelivered", Level = LogLevel.Warning,
        Message = "A message to {User} in a private chat was not delivered: {Failure}")]
    private partial void LogNotDelivered(long user, string failure);
}
