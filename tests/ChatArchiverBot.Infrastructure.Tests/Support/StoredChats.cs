using ChatArchiverBot.Application.Chats;
using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Infrastructure.Tests.Support;

/// <summary>The copy of the list of chats outside the state folder, standing in for the database.</summary>
internal sealed class StoredChats : IChatRegistryBackup
{
    public List<ArchivedChatState> Chats { get; } = [];

    public bool IsDown { get; set; }

    public int Reads { get; private set; }

    public Task<IReadOnlyList<ArchivedChatState>> ReadAsync(CancellationToken cancellationToken)
    {
        Reads++;
        return IsDown
            ? throw new RegistryUnavailableException("The registry file is missing and its copy in the database cannot be read.")
            : Task.FromResult<IReadOnlyList<ArchivedChatState>>([.. Chats]);
    }
}
