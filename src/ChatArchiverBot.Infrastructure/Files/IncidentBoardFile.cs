using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using ChatArchiverBot.Application.Monitoring;
using ChatArchiverBot.Domain.Monitoring;

namespace ChatArchiverBot.Infrastructure.Files;

/// <summary>
/// The incident board in <c>incidents.json</c>, so that a restart neither repeats an alert nor
/// forgets a reminder. A damaged file means an empty board: an ongoing problem reports itself again.
/// </summary>
public sealed class IncidentBoardFile : IIncidentBoardStore
{
    private const string InstantFormat = "yyyy-MM-ddTHH:mm:ssZ";

    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Indented = true,
    };

    private readonly StateLayout _layout;
    private readonly AlertRules _rules;

    public IncidentBoardFile(StateLayout layout, AlertRules rules)
    {
        _layout = layout;
        _rules = rules;
    }

    public async Task<IncidentBoard> LoadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_layout.IncidentsFile))
        {
            return new IncidentBoard(_rules);
        }

        byte[] content = await File.ReadAllBytesAsync(_layout.IncidentsFile, cancellationToken);
        try
        {
            return IncidentBoard.Restore(_rules, ReadStates(content));
        }
        catch (Exception exception) when (IsDamage(exception))
        {
            return new IncidentBoard(_rules);
        }
    }

    public Task SaveAsync(IncidentBoard board, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(board);
        return AtomicFile.WriteAsync(_layout.IncidentsFile, Write(board.Incidents.Select(incident => incident.ToState())), cancellationToken);
    }

    private static bool IsDamage(Exception exception) =>
        exception is JsonException or FormatException or InvalidOperationException or KeyNotFoundException or ArgumentException;

    private static List<IncidentState> ReadStates(ReadOnlyMemory<byte> content)
    {
        using JsonDocument document = JsonDocument.Parse(content);
        return [.. document.RootElement.GetProperty("incidents").EnumerateArray().Select(ReadState)];
    }

    private static IncidentState ReadState(JsonElement incident) =>
        new(
            new IncidentKey(Enum.Parse<IncidentKind>(incident.Text("kind").Required("kind")), incident.Text("subject") ?? string.Empty),
            incident.Instant("first_seen_at").Required("first_seen_at"),
            (int)incident.Number("occurrences").Required("occurrences"),
            incident.Text("last_reason") ?? string.Empty,
            incident.Instant("announced_at"),
            (int)(incident.Number("reminders_sent") ?? 0),
            incident.Instant("resolved_at"));

    private static byte[] Write(IEnumerable<IncidentState> states)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, WriterOptions))
        {
            writer.WriteStartObject();
            writer.WriteNumber("version", 1);
            writer.WriteStartArray("incidents");
            foreach (IncidentState state in states)
            {
                WriteState(writer, state);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return buffer.ToArray();
    }

    private static void WriteState(Utf8JsonWriter writer, IncidentState state)
    {
        writer.WriteStartObject();
        writer.WriteString("kind", state.Key.Kind.ToString());
        writer.WriteString("subject", state.Key.Subject);
        writer.WriteString("first_seen_at", Format(state.FirstSeenAt));
        writer.WriteNumber("occurrences", state.Occurrences);
        writer.WriteString("last_reason", state.LastReason);
        WriteInstant(writer, "announced_at", state.AnnouncedAt);
        writer.WriteNumber("reminders_sent", state.RemindersSent);
        WriteInstant(writer, "resolved_at", state.ResolvedAt);
        writer.WriteEndObject();
    }

    private static void WriteInstant(Utf8JsonWriter writer, string name, DateTimeOffset? instant)
    {
        if (instant is { } value)
        {
            writer.WriteString(name, Format(value));
        }
    }

    private static string Format(DateTimeOffset instant) => instant.UtcDateTime.ToString(InstantFormat, CultureInfo.InvariantCulture);
}
