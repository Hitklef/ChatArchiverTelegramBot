using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace ChatArchiverBot.Infrastructure.Database;

/// <summary>Puts a log line with its named fields into the queue for the database.</summary>
internal sealed class DatabaseLogger : ILogger
{
    private const string TemplateField = "{OriginalFormat}";
    private static readonly JsonWriterOptions WriterOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly string _category;
    private readonly LogBacklog _queue;
    private readonly TimeProvider _clock;

    public DatabaseLogger(string category, LogBacklog queue, TimeProvider clock)
    {
        _category = category;
        _queue = queue;
        _clock = clock;
    }

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    /// <summary>Debug lines stay out of the database: there is one per message.</summary>
    public bool IsEnabled(LogLevel logLevel) => logLevel is >= LogLevel.Information and not LogLevel.None;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        ArgumentNullException.ThrowIfNull(formatter);
        if (!IsEnabled(logLevel))
        {
            return;
        }

        _queue.Add(new LogRecord(
            _clock.GetUtcNow(),
            logLevel,
            _category,
            eventId.Id,
            eventId.Name,
            formatter(state, exception),
            FieldsOf(state as IReadOnlyList<KeyValuePair<string, object?>>),
            exception?.ToString()));
    }

    private static string? FieldsOf(IReadOnlyList<KeyValuePair<string, object?>>? fields)
    {
        if (fields is null)
        {
            return null;
        }

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, WriterOptions))
        {
            writer.WriteStartObject();
            foreach (KeyValuePair<string, object?> field in fields.Where(field => field.Key != TemplateField))
            {
                writer.WriteString(field.Key, Convert.ToString(field.Value, CultureInfo.InvariantCulture));
            }

            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }
}
