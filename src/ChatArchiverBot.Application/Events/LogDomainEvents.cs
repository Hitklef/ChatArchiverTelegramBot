using ChatArchiverBot.Domain;
using Microsoft.Extensions.Logging;

namespace ChatArchiverBot.Application.Events;

/// <summary>Writes every domain event to the technical log as a named record.</summary>
public sealed partial class LogDomainEvents : IEventReaction
{
    private readonly ILogger<LogDomainEvents> _logger;

    public LogDomainEvents(ILogger<LogDomainEvents> logger)
    {
        _logger = logger;
    }

    public Task HandleAsync(IDomainEvent domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        LogDomainEvent(domainEvent.GetType().Name, domainEvent);
        return Task.CompletedTask;
    }

    [LoggerMessage(EventId = 1111, EventName = "DomainEvent", Level = LogLevel.Information,
        Message = "{DomainEvent}: {Details}")]
    private partial void LogDomainEvent(string domainEvent, IDomainEvent details);
}
