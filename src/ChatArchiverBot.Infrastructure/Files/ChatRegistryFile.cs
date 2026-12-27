using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using ChatArchiverBot.Application.Chats;
using ChatArchiverBot.Domain.Chats;
using Microsoft.Extensions.Logging;

namespace ChatArchiverBot.Infrastructure.Files;

/// <summary>
/// The registry of chats in <c>chats.json</c>. Only the bot writes it. When the file is gone,
/// for example with the whole state folder, the list is taken from its copy outside that folder.
/// </summary>
public sealed partial class ChatRegistryFile : IChatRegistryStore
{
    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Indented = true,
    };

    private readonly StateLayout _layout;
    private readonly TimeProvider _clock;
    private readonly IChatRegistryBackup _backup;
    private readonly ILogger<ChatRegistryFile> _logger;

    public ChatRegistryFile(StateLayout layout, TimeProvider clock, IChatRegistryBackup backup, ILogger<ChatRegistryFile> logger)
    {
        _layout = layout;
        _clock = clock;
        _backup = backup;
        _logger = logger;
    }

    public async Task<ChatRegistry> LoadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_layout.RegistryFile))
        {
            return await RestoreFromBackupAsync(cancellationToken);
        }

        byte[] content = await File.ReadAllBytesAsync(_layout.RegistryFile, cancellationToken);
        try
        {
            return ChatRegistry.Restore(ReadStates(content));
        }
        catch (Exception exception) when (IsDamage(exception))
        {
            string copy = KeepDamagedCopy();
            throw new RegistryCorruptedException($"The registry file cannot be read; a copy is kept as {Path.GetFileName(copy)}.", exception);
        }
    }

    /// <summary>A new installation has no chats in either place and starts empty.</summary>
    private async Task<ChatRegistry> RestoreFromBackupAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<ArchivedChatState> states = await _backup.ReadAsync(cancellationToken);
        if (states.Count > 0)
        {
            LogRestored(states.Count);
        }

        return ChatRegistry.Restore(states);
    }

    public async Task SaveAsync(ChatRegistry registry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(registry);
        byte[] content = Write(registry.Chats.Select(chat => chat.ToState()));
        await AtomicFile.WriteAsync(_layout.RegistryFile, content, cancellationToken);
    }

    /// <summary>Reads the states out of the content of a registry file.</summary>
    public static IReadOnlyList<ArchivedChatState> ReadStates(ReadOnlyMemory<byte> content)
    {
        using JsonDocument document = JsonDocument.Parse(content);
        return [.. document.RootElement.GetProperty("chats").EnumerateArray().Select(ReadState)];
    }

    private static bool IsDamage(Exception exception) =>
        exception is JsonException or FormatException or InvalidOperationException or KeyNotFoundException or ArgumentException;

    private static ArchivedChatState ReadState(JsonElement chat) =>
        new(
            FolderName.Parse(chat.Text("folder")).Required("folder"),
            new ChatId(chat.Number("chat_id").Required("chat_id")),
            [.. chat.GetProperty("previous_chat_ids").EnumerateArray().Select(id => new ChatId(id.GetInt64()))],
            chat.Text("title").Required("title"),
            new UserId(chat.Number("added_by").Required("added_by")),
            chat.Instant("added_at").Required("added_at"),
            chat.GetProperty("active").GetBoolean());

    private static byte[] Write(IEnumerable<ArchivedChatState> states)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, WriterOptions))
        {
            writer.WriteStartObject();
            writer.WriteNumber("version", 1);
            writer.WriteStartArray("chats");
            foreach (ArchivedChatState state in states)
            {
                WriteState(writer, state);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return buffer.ToArray();
    }

    private static void WriteState(Utf8JsonWriter writer, ArchivedChatState state)
    {
        writer.WriteStartObject();
        writer.WriteString("folder", state.Folder.Value);
        writer.WriteNumber("chat_id", state.ChatId.Value);
        writer.WriteStartArray("previous_chat_ids");
        foreach (ChatId previous in state.PreviousChatIds)
        {
            writer.WriteNumberValue(previous.Value);
        }

        writer.WriteEndArray();
        writer.WriteString("title", state.Title);
        writer.WriteNumber("added_by", state.AddedBy.Value);
        writer.WriteString("added_at", state.AddedAt.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));
        writer.WriteBoolean("active", state.IsActive);
        writer.WriteEndObject();
    }

    private string KeepDamagedCopy()
    {
        string stamp = _clock.GetUtcNow().UtcDateTime.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        string copy = $"{_layout.RegistryFile}.bad-{stamp}";
        File.Copy(_layout.RegistryFile, copy, overwrite: true);
        return copy;
    }

    [LoggerMessage(EventId = 3001, EventName = "RegistryRestored", Level = LogLevel.Warning,
        Message = "The registry file was missing: {Count} chats were taken from the database copy. Entries that waited in the queues are lost")]
    private partial void LogRestored(int count);
}
