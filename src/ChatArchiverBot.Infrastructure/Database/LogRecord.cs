using Microsoft.Extensions.Logging;

namespace ChatArchiverBot.Infrastructure.Database;

/// <summary>One line of the technical log on its way to <c>ops.log</c>.</summary>
public sealed record LogRecord(
    DateTimeOffset LoggedAt,
    LogLevel Level,
    string Category,
    int EventId,
    string? EventName,
    string Message,
    string? Fields,
    string? Exception);
