using ChatArchiverBot.Application.Events;
using ChatArchiverBot.Domain;
using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Application.Chats;

/// <summary>The bot leaves a chat it was added to by somebody without the right.</summary>
public sealed class LeaveUnauthorizedChat : IEventReaction
{
    private readonly IChatGateway _gateway;

    public LeaveUnauthorizedChat(IChatGateway gateway)
    {
        _gateway = gateway;
    }

    public Task HandleAsync(IDomainEvent domainEvent, CancellationToken cancellationToken) =>
        domainEvent is UnauthorizedAddAttempted attempt
            ? _gateway.LeaveAsync(attempt.ChatId, cancellationToken)
            : Task.CompletedTask;
}
