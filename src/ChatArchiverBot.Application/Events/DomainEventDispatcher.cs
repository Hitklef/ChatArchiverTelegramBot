using ChatArchiverBot.Domain;
using Microsoft.Extensions.Logging;

namespace ChatArchiverBot.Application.Events;

/// <summary>Passes saved events to every handler. A failing handler never stops the others.</summary>
public sealed partial class DomainEventDispatcher
{
    private readonly IReadOnlyList<IEventReaction> _handlers;
    private readonly ILogger<DomainEventDispatcher> _logger;

    public DomainEventDispatcher(IEnumerable<IEventReaction> handlers, ILogger<DomainEventDispatcher> logger)
    {
        _handlers = [.. handlers];
        _logger = logger;
    }

    /// <summary>Returns the number of handler calls that failed.</summary>
    public async Task<int> DispatchAsync(IReadOnlyCollection<IDomainEvent> events, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(events);
        int failures = 0;
        foreach (IDomainEvent domainEvent in events)
        {
            foreach (IEventReaction handler in _handlers)
            {
                failures += await TryHandleAsync(handler, domainEvent, cancellationToken) ? 0 : 1;
            }
        }

        return failures;
    }

    private async Task<bool> TryHandleAsync(
        IEventReaction handler, IDomainEvent domainEvent, CancellationToken cancellationToken)
    {
        try
        {
            await handler.HandleAsync(domainEvent, cancellationToken);
            return true;
        }
#pragma warning disable CA1031 // One failing reaction must not stop the others; the caller reports the failure as an incident.
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            LogHandlerFailed(exception, handler.GetType().Name, domainEvent.GetType().Name);
            return false;
        }
    }

    [LoggerMessage(EventId = 1100, EventName = "EventHandlerFailed", Level = LogLevel.Error,
        Message = "Handler {Handler} failed on event {DomainEvent}")]
    private partial void LogHandlerFailed(Exception exception, string handler, string domainEvent);
}
