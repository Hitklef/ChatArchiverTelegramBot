namespace ChatArchiverBot.Domain.Monitoring;

/// <summary>Stored state of one incident, used to restore the board.</summary>
public sealed record IncidentState(
    IncidentKey Key,
    DateTimeOffset FirstSeenAt,
    int Occurrences,
    string LastReason,
    DateTimeOffset? AnnouncedAt,
    int RemindersSent,
    DateTimeOffset? ResolvedAt);
