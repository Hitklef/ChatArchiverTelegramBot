using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Application.Chats;

public interface IChatRegistryStore
{
    /// <summary>Returns an empty registry when nothing is stored yet, here or in the copy.</summary>
    /// <exception cref="RegistryUnavailableException">Nothing is stored here and the copy cannot be read now.</exception>
    /// <exception cref="RegistryCorruptedException">The stored registry cannot be trusted.</exception>
    Task<ChatRegistry> LoadAsync(CancellationToken cancellationToken);

    /// <summary>Saves the registry.</summary>
    Task SaveAsync(ChatRegistry registry, CancellationToken cancellationToken);
}
