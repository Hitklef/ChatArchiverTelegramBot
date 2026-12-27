namespace ChatArchiverBot.Domain.Monitoring;

public sealed record IncidentReminderDue(IncidentState Incident, DateTimeOffset At) : IDomainEvent;
