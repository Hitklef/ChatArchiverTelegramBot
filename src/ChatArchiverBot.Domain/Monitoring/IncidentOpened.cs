namespace ChatArchiverBot.Domain.Monitoring;

public sealed record IncidentOpened(IncidentState Incident, DateTimeOffset At) : IDomainEvent;
