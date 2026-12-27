namespace ChatArchiverBot.Application.Administration;

/// <summary>The bot asked an administrator to choose a user and waits for the answer until the time runs out.</summary>
internal sealed record PendingChoice(int RequestId, DateTimeOffset ExpiresAt);
