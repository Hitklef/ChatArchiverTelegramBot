namespace ChatArchiverBot.Domain.Chats;

public enum RemovalOutcome
{
    Removed,

    /// <summary>Nobody in the list has this number. A super administrator is answered the same way.</summary>
    NotFound,
    Self,

    /// <summary>The list could not be changed now; nothing changed.</summary>
    Unavailable,
}
