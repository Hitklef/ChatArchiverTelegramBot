using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Application.Chats;

/// <summary>
/// The second place the list of chats is kept, outside the state folder of the bot. It is read
/// only when the registry file is gone, so that the bot goes on with the chats it is in.
/// </summary>
public interface IChatRegistryBackup
{
    /// <summary>Returns no chats when none was ever stored.</summary>
    /// <exception cref="RegistryUnavailableException">The copy cannot be read now.</exception>
    Task<IReadOnlyList<ArchivedChatState>> ReadAsync(CancellationToken cancellationToken);
}
