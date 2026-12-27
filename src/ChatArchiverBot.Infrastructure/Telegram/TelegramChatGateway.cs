using System.Text.Json;
using ChatArchiverBot.Application.Chats;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types;
using ChatId = ChatArchiverBot.Domain.Chats.ChatId;

namespace ChatArchiverBot.Infrastructure.Telegram;

public sealed class TelegramChatGateway : IChatGateway
{
    /// <summary>The polling task waits for this answer: a request that hangs must not hold the archive up.</summary>
    private static readonly TimeSpan AnswerWait = TimeSpan.FromSeconds(10);

    private readonly ITelegramBotClient _client;

    public TelegramChatGateway(ITelegramBotClient client)
    {
        _client = client;
    }

    public Task LeaveAsync(ChatId chat, CancellationToken cancellationToken) =>
        _client.LeaveChat(chat.Value, cancellationToken);

    /// <summary>Asks Telegram about the bot's own membership: the one question whose answer names both cases.</summary>
    public async Task<ChatPresence> CheckAsync(ChatId chat, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(AnswerWait);
        try
        {
            ChatMember member = await _client.GetChatMember(chat.Value, _client.BotId, limit.Token);
            return member.IsInChat ? ChatPresence.Present : ChatPresence.NotMember;
        }
        catch (ApiRequestException exception)
        {
            return PresenceAnswer.OfError(exception.ErrorCode, exception.Message);
        }
        catch (Exception exception) when (IsNoAnswer(exception, cancellationToken))
        {
            return ChatPresence.Unknown;
        }
    }

    private static bool IsNoAnswer(Exception exception, CancellationToken cancellationToken) =>
        !cancellationToken.IsCancellationRequested
        && exception is RequestException or HttpRequestException or OperationCanceledException or IOException or JsonException;
}
