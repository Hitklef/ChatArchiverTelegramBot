using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Application.Chats;

/// <summary>Holds the chat registry that was read at startup. Only the update path changes it.</summary>
public sealed class ChatDirectory
{
    private readonly IChatRegistryStore _store;
    private ChatRegistry? _registry;
    private bool _isStale;

    public ChatDirectory(IChatRegistryStore store)
    {
        _store = store;
    }

    public ChatRegistry Registry =>
        _registry ?? throw new InvalidOperationException("The chat registry is not loaded yet.");

    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        _registry = await _store.LoadAsync(cancellationToken);
        _isStale = false;
    }

    public Task SaveAsync(CancellationToken cancellationToken) => _store.SaveAsync(Registry, cancellationToken);

    /// <summary>
    /// After a failed write the registry in memory may hold a change the file does not: a retry
    /// would find the change already made and never save it. So what is in memory is distrusted.
    /// </summary>
    public void Distrust() => _isStale = true;

    /// <summary>Goes back to what is on disk when the registry in memory is distrusted.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        if (!_isStale)
        {
            return;
        }

        ChatRegistry registry = await _store.LoadAsync(cancellationToken);
        await _store.SaveAsync(registry, cancellationToken);
        _registry = registry;
        _isStale = false;
    }
}
