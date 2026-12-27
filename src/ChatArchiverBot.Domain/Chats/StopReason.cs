namespace ChatArchiverBot.Domain.Chats;

/// <summary>Why the archiving of a chat stopped.</summary>
public enum StopReason
{
    /// <summary>The administrator who added the bot to this chat removed it.</summary>
    RemovedByAdder,

    /// <summary>Somebody else removed the bot.</summary>
    RemovedByUser,

    /// <summary>The bot was removed and Telegram names no person: an anonymous group administrator.</summary>
    RemovedByUnknown,

    /// <summary>Telegram says the chat no longer exists.</summary>
    ChatDeleted,

    /// <summary>The bot is no longer a member, and no update ever said who removed it.</summary>
    MembershipLost,
}
