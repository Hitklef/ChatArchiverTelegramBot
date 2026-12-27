using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Application.Administration;

/// <summary>A person chosen with the button the bot showed, and the number of the request the choice answers.</summary>
public sealed record SharedUser(int RequestId, UserId Id, string? Name);
