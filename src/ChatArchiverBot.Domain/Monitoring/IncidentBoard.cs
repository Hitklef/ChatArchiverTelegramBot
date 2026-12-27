namespace ChatArchiverBot.Domain.Monitoring;

/// <summary>
/// Everything that currently needs a person. Guarantees: one ongoing incident per key, a trouble
/// that passed before its threshold is never announced, one announcement at the start, reminders
/// by schedule and one announcement at the end.
/// </summary>
public sealed class IncidentBoard : AggregateRoot
{
    private readonly List<Incident> _incidents = [];
    private readonly AlertRules _rules;

    public IncidentBoard(AlertRules rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        _rules = rules;
    }

    public IReadOnlyList<Incident> Incidents => _incidents;

    public static IncidentBoard Restore(AlertRules rules, IEnumerable<IncidentState> states)
    {
        ArgumentNullException.ThrowIfNull(states);
        var board = new IncidentBoard(rules);
        board._incidents.AddRange(states.Select(state => new Incident(state)));
        return board;
    }

    /// <summary>A failure with this key happened. A repeat raises the counter instead of opening a second incident.</summary>
    public void Report(IncidentKey key, string reason, DateTimeOffset now)
    {
        Incident? ongoing = Ongoing(key);
        if (ongoing is null)
        {
            _incidents.Add(new Incident(new IncidentState(key, now, 1, reason, null, 0, null)));
            return;
        }

        ongoing.Repeat(reason);
    }

    /// <summary>The failure with this key has passed.</summary>
    public void Clear(IncidentKey key, DateTimeOffset now)
    {
        Incident? ongoing = Ongoing(key);
        if (ongoing is null)
        {
            return;
        }

        if (ongoing.AnnouncedAt is null)
        {
            // Nobody was told about it, so nobody is told that it ended.
            _incidents.Remove(ongoing);
            return;
        }

        ongoing.Resolve(now);
    }

    /// <summary>What should be announced at this moment. Changes nothing.</summary>
    public IReadOnlyList<DueNotice> CollectDue(DateTimeOffset now)
    {
        var due = new List<DueNotice>();
        foreach (Incident incident in _incidents)
        {
            if (incident.DueNotice(_rules, now) is { } kind)
            {
                due.Add(new DueNotice(kind, incident.ToState()));
            }
        }

        return due;
    }

    /// <summary>The notice was delivered to people.</summary>
    public void MarkAnnounced(DueNotice notice, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(notice);
        Incident? incident = _incidents.Find(candidate =>
            candidate.Key == notice.Incident.Key && candidate.FirstSeenAt == notice.Incident.FirstSeenAt);
        if (incident is null)
        {
            return;
        }

        Raise(Announce(incident, notice.Kind, now));
    }

    private Incident? Ongoing(IncidentKey key) =>
        _incidents.Find(incident => incident.IsOngoing && incident.Key == key);

    private IDomainEvent Announce(Incident incident, NoticeKind kind, DateTimeOffset now)
    {
        switch (kind)
        {
            case NoticeKind.Opened:
                incident.MarkOpened(now);
                return new IncidentOpened(incident.ToState(), now);
            case NoticeKind.Reminder:
                incident.MarkReminded();
                return new IncidentReminderDue(incident.ToState(), now);
            default:
                _incidents.Remove(incident);
                return new IncidentResolved(incident.ToState(), now);
        }
    }
}
