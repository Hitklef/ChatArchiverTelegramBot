namespace ChatArchiverBot.Domain.Chats;

/// <summary>Result of an attempt to register a chat; <see cref="Chat"/> is null only when refused.</summary>
public sealed record Registration(RegistrationOutcome Outcome, ArchivedChat? Chat);
