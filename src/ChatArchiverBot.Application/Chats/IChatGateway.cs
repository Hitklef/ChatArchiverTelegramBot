using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Application.Chats;

public interface IChatGateway
{
    Task LeaveAsync(ChatId chat, CancellationToken cancellationToken);

    /// <summary>Never throws for a failure of Telegram or of the network: that is <see cref="ChatPresence.Unknown"/>.</summary>
    Task<ChatPresence> CheckAsync(ChatId chat, CancellationToken cancellationToken);
}
