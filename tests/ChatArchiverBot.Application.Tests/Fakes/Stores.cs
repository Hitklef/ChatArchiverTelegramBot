using ChatArchiverBot.Application.Chats;
using ChatArchiverBot.Application.Events;
using ChatArchiverBot.Application.Monitoring;
using ChatArchiverBot.Domain;
using ChatArchiverBot.Domain.Chats;
using ChatArchiverBot.Domain.Monitoring;

namespace ChatArchiverBot.Application.Tests.Fakes;

internal sealed class InMemoryRegistryStore : IChatRegistryStore
{
    public IReadOnlyList<ArchivedChatState> Saved { get; private set; } = [];

    public int Saves { get; private set; }

    public bool IsCorrupted { get; set; }

    public bool IsUnavailable { get; set; }

    public Task<ChatRegistry> LoadAsync(CancellationToken cancellationToken) =>
        IsUnavailable ? throw new RegistryUnavailableException("the copy cannot be read") : LoadStoredAsync();

    private Task<ChatRegistry> LoadStoredAsync() =>
        IsCorrupted
            ? throw new RegistryCorruptedException("chats.json is not valid JSON")
            : Task.FromResult(ChatRegistry.Restore(Saved));

    public Task SaveAsync(ChatRegistry registry, CancellationToken cancellationToken)
    {
        Saved = [.. registry.Chats.Select(chat => chat.ToState())];
        Saves++;
        return Task.CompletedTask;
    }
}

internal sealed class InMemoryBoardStore : IIncidentBoardStore
{
    private readonly AlertRules _rules;

    public InMemoryBoardStore(AlertRules rules)
    {
        _rules = rules;
    }

    public IReadOnlyList<IncidentState> Saved { get; private set; } = [];

    public int Saves { get; private set; }

    public bool FailsToSave { get; set; }

    public Task<IncidentBoard> LoadAsync(CancellationToken cancellationToken) =>
        Task.FromResult(IncidentBoard.Restore(_rules, Saved));

    public Task SaveAsync(IncidentBoard board, CancellationToken cancellationToken)
    {
        if (FailsToSave)
        {
            throw new IOException("disk full");
        }

        Saved = [.. board.Incidents.Select(incident => incident.ToState())];
        Saves++;
        return Task.CompletedTask;
    }
}

internal sealed class RecordingNotifier : IAdminNotifier
{
    public List<string> Sent { get; } = [];

    public bool IsDown { get; set; }

    public Task<bool> SendAsync(string text, CancellationToken cancellationToken)
    {
        if (IsDown)
        {
            return Task.FromResult(false);
        }

        Sent.Add(text);
        return Task.FromResult(true);
    }
}

internal sealed class RecordingGateway : IChatGateway
{
    public List<ChatId> Left { get; } = [];

    public List<ChatId> Asked { get; } = [];

    /// <summary>What Telegram answers about each chat; a chat not named here is there.</summary>
    public Dictionary<ChatId, ChatPresence> Presence { get; } = [];

    public Task<ChatPresence> CheckAsync(ChatId chat, CancellationToken cancellationToken)
    {
        Asked.Add(chat);
        return Task.FromResult(Presence.GetValueOrDefault(chat, ChatPresence.Present));
    }

    public Task LeaveAsync(ChatId chat, CancellationToken cancellationToken)
    {
        Left.Add(chat);
        return Task.CompletedTask;
    }
}

internal sealed class RecordingReaction : IEventReaction
{
    public List<IDomainEvent> Seen { get; } = [];

    public bool Fails { get; set; }

    public Task HandleAsync(IDomainEvent domainEvent, CancellationToken cancellationToken)
    {
        Seen.Add(domainEvent);
        return Fails ? throw new InvalidOperationException("handler broke") : Task.CompletedTask;
    }
}
