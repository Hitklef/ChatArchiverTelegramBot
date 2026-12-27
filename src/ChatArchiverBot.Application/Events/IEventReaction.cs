using ChatArchiverBot.Domain;

namespace ChatArchiverBot.Application.Events;

/// <summary>A reaction to domain events. It receives every event and acts on the kinds it cares about.</summary>
public interface IEventReaction
{
    Task HandleAsync(IDomainEvent domainEvent, CancellationToken cancellationToken);
}
