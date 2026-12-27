using System.Text;
using ChatArchiverBot.Application.Archiving;
using ChatArchiverBot.Domain.Archive;
using ChatArchiverBot.Domain.Chats;
using ChatArchiverBot.Infrastructure.Files;
using ChatArchiverBot.Infrastructure.Outbox;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace ChatArchiverBot.Infrastructure.Database;

/// <summary>
/// Keeps the copy in the database: the chats from the registry file, and the messages from the
/// pieces of the outbox the archive already has. A piece is deleted only after all its lines are
/// committed; copying it twice changes nothing, because a message is told apart by its key.
/// </summary>
public sealed partial class DatabaseCopier : IArchiveReader
{
    private const int LinesPerTransaction = 500;

    private const string InsertMessage = """
        insert into archive.messages
            (key, folder, month, event, chat_id, msg_id, kind, date, edit_date, sender_id, sender_name, text, entry, saved_at)
        values ($1, $2, $3, $4, $5, $6, $7, $8, $9, $10, $11, $12, $13, $14)
        on conflict (key) do nothing
        """;

    private const string SaveChat = """
        insert into archive.chats (folder, chat_id, previous_chat_ids, title, is_active, added_by, added_at)
        values ($1, $2, $3, $4, $5, $6, $7)
        on conflict (folder) do update set
            chat_id = excluded.chat_id,
            previous_chat_ids = excluded.previous_chat_ids,
            title = excluded.title,
            is_active = excluded.is_active,
            added_by = excluded.added_by,
            added_at = excluded.added_at,
            updated_at = now()
        """;

    private readonly StateLayout _layout;
    private readonly FileOutbox _outbox;
    private readonly NpgsqlDataSource _database;
    private readonly ILogger<DatabaseCopier> _logger;
    private byte[] _copiedRegistry = [];

    public DatabaseCopier(StateLayout layout, FileOutbox outbox, NpgsqlDataSource database, ILogger<DatabaseCopier> logger)
    {
        _layout = layout;
        _outbox = outbox;
        _database = database;
        _logger = logger;
    }

    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        await using NpgsqlConnection connection = await _database.OpenConnectionAsync(cancellationToken);
        await CopyChatsAsync(connection, cancellationToken);
        foreach (OutboxSegment segment in _outbox.Folders().SelectMany(_outbox.SentSegments))
        {
            await CopyAsync(connection, segment, cancellationToken);
        }
    }

    /// <summary>The rows of a piece: one per line that can be read. A broken line gives no row and is counted.</summary>
    public static IReadOnlyList<MessageRow> RowsOf(OutboxSegment segment, ReadOnlyMemory<byte> content, out int unreadable)
    {
        ArgumentNullException.ThrowIfNull(segment);
        IReadOnlyList<ReadOnlyMemory<byte>> lines = JsonLines.Split(content);
        MessageRow[] rows = [.. lines.SelectMany(line => AsRow(segment, line))];
        unreadable = lines.Count - rows.Length;
        return rows;
    }

    private static IEnumerable<MessageRow> AsRow(OutboxSegment segment, ReadOnlyMemory<byte> line) =>
        EntryLineReader.TryRead(line) is { } stored
            ? [new MessageRow(segment.Folder, segment.Month, stored.Entry, stored.SavedAt, Encoding.UTF8.GetString(line.Span))]
            : [];

    private async Task CopyAsync(NpgsqlConnection connection, OutboxSegment segment, CancellationToken cancellationToken)
    {
        byte[] content = await File.ReadAllBytesAsync(segment.Path, cancellationToken);
        IReadOnlyList<MessageRow> rows = RowsOf(segment, content, out int unreadable);
        foreach (MessageRow[] part in rows.Chunk(LinesPerTransaction))
        {
            await InsertAsync(connection, part, cancellationToken);
        }

        if (unreadable > 0)
        {
            LogUnreadable(segment.Folder.Value, unreadable);
        }

        // Only now: every row of the piece is committed. Had anything above failed, the piece would wait for the next pass.
        FileOutbox.Remove(segment);
    }

    private static async Task InsertAsync(NpgsqlConnection connection, MessageRow[] rows, CancellationToken cancellationToken)
    {
        await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var batch = new NpgsqlBatch(connection, transaction);
        foreach (MessageRow row in rows)
        {
            batch.BatchCommands.Add(MessageCommand(row));
        }

        await batch.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static NpgsqlBatchCommand MessageCommand(MessageRow row)
    {
        ArchiveEntry entry = row.Entry;
        return Command(
            InsertMessage,
            Sql.Text(entry.Key.Value),
            Sql.Text(row.Folder.Value),
            Sql.Text(row.Month.ToString()),
            Sql.Text(EntryNames.Of(entry.Event)),
            Sql.Number(entry.ChatId.Value),
            Sql.Number(entry.MessageId?.Value),
            Sql.Text(KindOf(entry.Content)),
            Sql.Instant(entry.Date),
            Sql.Instant(entry.EditDate),
            Sql.Number(entry.From?.Id.Value),
            Sql.Text(entry.From?.Name),
            Sql.Text(entry.Content?.Text),
            Sql.Json(row.Line),
            Sql.Instant(row.ReceivedAt));
    }

    private static string? KindOf(MessageContent? content) => content is null ? null : EntryNames.Of(content.Kind);

    private static NpgsqlBatchCommand Command(string text, params NpgsqlParameter[] parameters)
    {
        var command = new NpgsqlBatchCommand(text);
        command.Parameters.AddRange(parameters);
        return command;
    }

    /// <summary>The registry file is written whole and replaced in one step, so it is always read complete.</summary>
    private async Task CopyChatsAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        if (!File.Exists(_layout.RegistryFile))
        {
            return;
        }

        byte[] content = await AtomicFile.ReadAsync(_layout.RegistryFile, cancellationToken);
        if (content.AsSpan().SequenceEqual(_copiedRegistry))
        {
            return;
        }

        await using var batch = new NpgsqlBatch(connection);
        foreach (ArchivedChatState chat in ChatRegistryFile.ReadStates(content))
        {
            batch.BatchCommands.Add(ChatCommand(chat));
        }

        if (batch.BatchCommands.Count > 0)
        {
            await batch.ExecuteNonQueryAsync(cancellationToken);
        }

        _copiedRegistry = content;
    }

    private static NpgsqlBatchCommand ChatCommand(ArchivedChatState chat) =>
        Command(
            SaveChat,
            Sql.Text(chat.Folder.Value),
            Sql.Number(chat.ChatId.Value),
            Sql.Numbers([.. chat.PreviousChatIds.Select(id => id.Value)]),
            Sql.Text(chat.Title),
            Sql.Flag(chat.IsActive),
            Sql.Number(chat.AddedBy.Value),
            Sql.Instant(chat.AddedAt));

    [LoggerMessage(EventId = 2100, EventName = "UnreadableLines", Level = LogLevel.Warning,
        Message = "{Count} lines of the queue of {Folder} cannot be read and have no row in the database")]
    private partial void LogUnreadable(string folder, int count);
}
