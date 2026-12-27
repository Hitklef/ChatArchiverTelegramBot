namespace ChatArchiverBot.Domain;

/// <summary>Base of every aggregate: collects the events the aggregate raised until they are dispatched.</summary>
public abstract class AggregateRoot
{
    private readonly List<IDomainEvent> _events = [];

    /// <summary>Returns the events raised since the last call and forgets them.</summary>
    public IReadOnlyList<IDomainEvent> DequeueEvents()
    {
        IDomainEvent[] raised = [.. _events];
        _events.Clear();
        return raised;
    }

    protected void Raise(IDomainEvent domainEvent) => _events.Add(domainEvent);
}
