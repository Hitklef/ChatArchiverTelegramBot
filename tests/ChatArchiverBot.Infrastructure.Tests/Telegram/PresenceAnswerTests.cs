using ChatArchiverBot.Application.Chats;
using ChatArchiverBot.Infrastructure.Telegram;

namespace ChatArchiverBot.Infrastructure.Tests.Telegram;

public sealed class PresenceAnswerTests
{
    [Theory]
    [InlineData(403, "Forbidden: the group chat was deleted", ChatPresence.Deleted)]
    [InlineData(400, "Bad Request: group chat was deactivated", ChatPresence.Deleted)]
    [InlineData(403, "Forbidden: bot was kicked from the supergroup chat", ChatPresence.NotMember)]
    [InlineData(403, "Forbidden: bot is not a member of the supergroup chat", ChatPresence.NotMember)]
    [InlineData(403, "Forbidden: not enough rights", ChatPresence.Unknown)]
    [InlineData(400, "Bad Request: chat not found", ChatPresence.Unavailable)]
    [InlineData(400, "Bad Request: group chat was upgraded to a supergroup chat", ChatPresence.Unknown)]
    [InlineData(429, "Too Many Requests: retry after 5", ChatPresence.Unknown)]
    [InlineData(502, "Bad Gateway", ChatPresence.Unknown)]
    public void Error_of_bot_api_is_read_as_an_answer_about_the_chat(int code, string description, ChatPresence expected) =>
        Assert.Equal(expected, PresenceAnswer.OfError(code, description));
}
