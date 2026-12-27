using ChatArchiverBot.Domain.Monitoring;

namespace ChatArchiverBot.Application.Monitoring;

/// <summary>What the watchdog saw for one incident key: a reason when it is failing, null when it is fine.</summary>
public sealed record ReaderHealth(IncidentKey Key, string? FailureReason);
