namespace ChatArchiverBot.Domain.Chats;

public enum AdditionOutcome
{
    Added,
    AlreadyThere,

    /// <summary>Oneself, a number that is nobody, or somebody who cannot be chosen; the answer does not say which.</summary>
    NotAllowed,

    /// <summary>The list could not be changed now; nothing changed.</summary>
    Unavailable,
}
