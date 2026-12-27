namespace ChatArchiverBot.Domain.Monitoring;

/// <summary>
/// One trouble on the board. It is first only noticed, becomes open once announced, and is
/// resolved when the trouble has passed.
/// </summary>
public sealed class Incident
{
    internal Incident(IncidentState state)
    {
        Key = state.Key;
        FirstSeenAt = state.FirstSeenAt;
        Occurrences = state.Occurrences;
        LastReason = state.LastReason;
        AnnouncedAt = state.AnnouncedAt;
        RemindersSent = state.RemindersSent;
        ResolvedAt = state.ResolvedAt;
    }

    public IncidentKey Key { get; }

    public DateTimeOffset FirstSeenAt { get; }

    public int Occurrences { get; private set; }

    public string LastReason { get; private set; }

    public DateTimeOffset? AnnouncedAt { get; private set; }

    public int RemindersSent { get; private set; }

    public DateTimeOffset? ResolvedAt { get; private set; }

    public bool IsOngoing => ResolvedAt is null;

    public IncidentState ToState() =>
        new(Key, FirstSeenAt, Occurrences, LastReason, AnnouncedAt, RemindersSent, ResolvedAt);

    internal void Repeat(string reason)
    {
        Occurrences++;
        LastReason = reason;
    }

    internal void Resolve(DateTimeOffset at) => ResolvedAt = at;

    internal void MarkOpened(DateTimeOffset at) => AnnouncedAt = at;

    internal void MarkReminded() => RemindersSent++;

    internal NoticeKind? DueNotice(AlertRules rules, DateTimeOffset now)
    {
        if (ResolvedAt is not null)
        {
            return NoticeKind.Resolved;
        }

        if (AnnouncedAt is not { } announcedAt)
        {
            return now - FirstSeenAt >= rules.ThresholdFor(Key.Kind) ? NoticeKind.Opened : null;
        }

        return now >= rules.ReminderDueAt(announcedAt, RemindersSent) ? NoticeKind.Reminder : null;
    }
}
