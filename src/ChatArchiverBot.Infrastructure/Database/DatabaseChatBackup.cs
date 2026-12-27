using ChatArchiverBot.Application.Chats;
using ChatArchiverBot.Domain.Chats;
using Npgsql;

namespace ChatArchiverBot.Infrastructure.Database;

/// <summary>The list of chats as the database copy holds it; it follows the registry file within a minute.</summary>
public sealed class DatabaseChatBackup : IChatRegistryBackup
{
    private const string Chats = """
        select folder, chat_id, previous_chat_ids, title, added_by, added_at, is_active
        from archive.chats
        order by added_at, folder
        """;

    private readonly NpgsqlDataSource _database;

    public DatabaseChatBackup(NpgsqlDataSource database)
    {
        _database = database;
    }

    public async Task<IReadOnlyList<ArchivedChatState>> ReadAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await ReadChatsAsync(cancellationToken);
        }
#pragma warning disable CA1031 // Whatever keeps the copy from being read, the answer is the same: the list of chats is not known now.
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            throw new RegistryUnavailableException("The registry file is missing and its copy in the database cannot be read.", exception);
        }
    }

    private async Task<IReadOnlyList<ArchivedChatState>> ReadChatsAsync(CancellationToken cancellationToken)
    {
        var chats = new List<ArchivedChatState>();
        await using NpgsqlCommand command = _database.CreateCommand(Chats);
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            chats.Add(StateOf(reader));
        }

        return chats;
    }

    private static ArchivedChatState StateOf(NpgsqlDataReader row) =>
        new(
            FolderName.Parse(row.GetString(0)) ?? throw new FormatException("A stored folder name is not valid."),
            new ChatId(row.GetInt64(1)),
            [.. row.GetFieldValue<long[]>(2).Select(id => new ChatId(id))],
            row.GetString(3),
            new UserId(row.GetInt64(4)),
            row.GetFieldValue<DateTimeOffset>(5),
            row.GetBoolean(6));
}
