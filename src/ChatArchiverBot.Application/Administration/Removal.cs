using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Application.Administration;

/// <summary>How a removal ended, and who was removed when it was done.</summary>
public sealed record Removal(RemovalOutcome Outcome, Administrator? Removed);
