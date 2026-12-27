namespace ChatArchiverBot.Domain.Monitoring;

public sealed record IncidentResolved(IncidentState Incident, DateTimeOffset At) : IDomainEvent;
