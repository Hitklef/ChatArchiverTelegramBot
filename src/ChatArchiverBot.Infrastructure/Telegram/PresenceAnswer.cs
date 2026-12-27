using ChatArchiverBot.Application.Chats;

namespace ChatArchiverBot.Infrastructure.Telegram;

/// <summary>Reads an error of Bot API as an answer to "is the bot still in this chat".</summary>
public static class PresenceAnswer
{
    private const int Forbidden = 403;
    private static readonly string[] SaysDeleted = ["deleted", "deactivated"];
    private static readonly string[] SaysNotMember = ["kicked", "not a member"];

    /// <summary>
    /// Only words that name a deletion or a lost membership count as one: any other refusal may be
    /// about something else, and a chat stopped by mistake loses messages. "Chat not found" is also what a chat out of
    /// reach answers, so it is its own case; a limit or a server error says nothing at all.
    /// </summary>
    public static ChatPresence OfError(int errorCode, string description)
    {
        ArgumentNullException.ThrowIfNull(description);
        if (Says(description, SaysDeleted))
        {
            return ChatPresence.Deleted;
        }

        if (errorCode == Forbidden && Says(description, SaysNotMember))
        {
            return ChatPresence.NotMember;
        }

        return description.Contains("chat not found", StringComparison.OrdinalIgnoreCase)
            ? ChatPresence.Unavailable
            : ChatPresence.Unknown;
    }

    private static bool Says(string description, string[] words) =>
        words.Any(word => description.Contains(word, StringComparison.OrdinalIgnoreCase));
}
