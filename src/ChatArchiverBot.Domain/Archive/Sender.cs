using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Domain.Archive;

/// <summary>Who wrote and what they were called at that moment.</summary>
public sealed record Sender(UserId Id, string Name, string? Username);
