namespace ChatArchiverBot.Application.Chats;

/// <summary>What Telegram answers when asked whether the bot is still in a chat.</summary>
public enum ChatPresence
{
    /// <summary>No answer that can be relied on: a network failure, a limit, an unexpected error.</summary>
    Unknown,

    Present,

    /// <summary>Telegram says in so many words that the chat is deleted.</summary>
    Deleted,

    /// <summary>The chat exists and the bot is not in it.</summary>
    NotMember,

    /// <summary>"Chat not found": deleted, or merely out of reach. Not proof enough to stop archiving.</summary>
    Unavailable,
}
