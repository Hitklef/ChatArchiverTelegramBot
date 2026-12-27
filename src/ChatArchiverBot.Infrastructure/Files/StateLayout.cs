namespace ChatArchiverBot.Infrastructure.Files;

/// <summary>
/// Where the bot keeps what it needs between two starts. Nothing here is an archive: the registry
/// of chats, the open incidents, and the queues of entries not yet delivered.
/// </summary>
public sealed class StateLayout
{
    private readonly string _stateRoot;

    public StateLayout(string stateRoot)
    {
        _stateRoot = stateRoot;
    }

    public string RegistryFile => Path.Combine(_stateRoot, "chats.json");

    public string IncidentsFile => Path.Combine(_stateRoot, "incidents.json");

    /// <summary>The copy of the administrators kept in the database: what the bot starts with while the database does not answer.</summary>
    public string AdministratorsFile => Path.Combine(_stateRoot, "admins.json");

    /// <summary>One folder per chat, named as the folder of the chat in the archive.</summary>
    public string OutboxRoot => Path.Combine(_stateRoot, "outbox");

    /// <summary>Files on their way from Telegram to the archive: each lives only while it is being passed on.</summary>
    public string TemporaryRoot => Path.Combine(_stateRoot, "tmp");
}
