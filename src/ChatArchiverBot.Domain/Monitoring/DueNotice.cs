namespace ChatArchiverBot.Domain.Monitoring;

/// <summary>A message about an incident that should be sent to people now.</summary>
public sealed record DueNotice(NoticeKind Kind, IncidentState Incident);
