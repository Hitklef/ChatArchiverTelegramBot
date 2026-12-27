namespace ChatArchiverBot.Domain.Monitoring;

/// <summary>How long each kind of trouble may last before people are told, and when they are reminded.</summary>
public sealed class AlertRules
{
    private static readonly TimeSpan RepeatInterval = TimeSpan.FromDays(1);
    private readonly IReadOnlyDictionary<IncidentKind, TimeSpan> _thresholds;
    private readonly IReadOnlyList<TimeSpan> _reminders;

    /// <param name="thresholds">Kinds that are not listed are announced at once.</param>
    /// <param name="reminders">Delays after the first announcement; after the last one reminders repeat daily.</param>
    public AlertRules(IReadOnlyDictionary<IncidentKind, TimeSpan> thresholds, IReadOnlyList<TimeSpan> reminders)
    {
        ArgumentNullException.ThrowIfNull(thresholds);
        ArgumentNullException.ThrowIfNull(reminders);
        _thresholds = thresholds;
        _reminders = reminders;
    }

    public TimeSpan ThresholdFor(IncidentKind kind) => _thresholds.GetValueOrDefault(kind, TimeSpan.Zero);

    public DateTimeOffset ReminderDueAt(DateTimeOffset announcedAt, int remindersSent)
    {
        if (remindersSent < _reminders.Count)
        {
            return announcedAt + _reminders[remindersSent];
        }

        TimeSpan lastScheduled = _reminders.Count == 0 ? TimeSpan.Zero : _reminders[^1];
        return announcedAt + lastScheduled + (RepeatInterval * (remindersSent - _reminders.Count + 1));
    }
}
