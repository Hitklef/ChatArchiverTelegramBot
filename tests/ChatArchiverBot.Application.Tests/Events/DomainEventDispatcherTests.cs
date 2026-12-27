using ChatArchiverBot.Application.Events;
using ChatArchiverBot.Application.Tests.Fakes;
using ChatArchiverBot.Domain;
using ChatArchiverBot.Domain.Chats;
using Microsoft.Extensions.Logging.Abstractions;

namespace ChatArchiverBot.Application.Tests.Events;

public class DomainEventDispatcherTests
{
    [Fact]
    public async Task Dispatch_OneHandlerFails_OthersStillGetEveryEvent()
    {
        var broken = new RecordingReaction { Fails = true };
        var healthy = new RecordingReaction();
        var dispatcher = new DomainEventDispatcher([broken, healthy], NullLogger<DomainEventDispatcher>.Instance);
        IDomainEvent[] events =
        [
            new ChatRenamed(FolderName.From("Склад", 140), new ChatId(-10), "a"),
            new ChatRenamed(FolderName.From("Склад", 140), new ChatId(-10), "b"),
        ];

        int failures = await dispatcher.DispatchAsync(events, CancellationToken.None);

        Assert.Equal(2, failures);
        Assert.Equal(events, healthy.Seen);
    }
}
