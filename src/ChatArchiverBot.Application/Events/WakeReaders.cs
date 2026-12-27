using ChatArchiverBot.Domain;

namespace ChatArchiverBot.Application.Events;

/// <summary>Any saved change of the archive or the registry wakes the readers; they find the new data themselves.</summary>
public sealed class WakeReaders : IEventReaction
{
    private readonly ReaderSignals _signals;
    private readonly TimeProvider _clock;

    public WakeReaders(ReaderSignals signals, TimeProvider clock)
    {
        _signals = signals;
        _clock = clock;
    }

    public Task HandleAsync(IDomainEvent domainEvent, CancellationToken cancellationToken)
    {
        _signals.NotifyAll(_clock.GetUtcNow());
        return Task.CompletedTask;
    }
}
