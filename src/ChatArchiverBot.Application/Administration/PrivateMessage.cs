using ChatArchiverBot.Application.Archiving;
using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Application.Administration;

/// <summary>A message somebody wrote to the bot in a private chat. Never archived; its text never reaches a log.</summary>
public sealed record PrivateMessage(UserId From, string FromName, string? Text, SharedUser? Shared) : IncomingUpdate;
