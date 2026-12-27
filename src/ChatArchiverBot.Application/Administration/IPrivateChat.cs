using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Application.Administration;

/// <summary>What the bot says to one person in a private chat.</summary>
public interface IPrivateChat
{
    /// <summary>Returns false when the message did not reach the person, for example because they never started the bot. Never throws for that.</summary>
    Task<bool> SendAsync(UserId person, string text, CancellationToken cancellationToken);

    /// <summary>Sends the text with a button that lets the person choose one user; the choice comes back with the request number.</summary>
    Task<bool> AskForUserAsync(UserId person, string text, string button, int requestId, CancellationToken cancellationToken);
}
