using System.Globalization;
using System.Text.Json;
using ChatArchiverBot.Infrastructure.Tests.Support;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace ChatArchiverBot.Infrastructure.Tests.Telegram;

/// <summary>Updates as Bot API sends them, written as JSON.</summary>
internal static class Updates
{
    public const long Admin = 1;
    public const long Stranger = 99;
    public const string Group = """{"id":-1001234,"type":"supergroup","title":"ЖК Соняшник"}""";
    public const string Ivan = """{"id":11,"is_bot":false,"first_name":"Іван","last_name":"Петренко","username":"ivan_p"}""";

    private static int _nextId = 100;

    public static string Unix(DateTimeOffset at) => at.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

    /// <summary>A message update; <paramref name="fields"/> are the fields of the message after the common ones.</summary>
    public static string Message(long id, DateTimeOffset at, string fields, string chat = Group, string kind = "message") =>
        $$"""{"update_id":{{NextId()}},"{{kind}}":{"message_id":{{id}},"date":{{Unix(at)}},"chat":{{chat}},"from":{{Ivan}},{{fields}}""" + "}}";

    public static string Text(long id, DateTimeOffset at, string text, string chat = Group) =>
        Message(id, at, $"\"text\":{JsonSerializer.Serialize(text)}", chat);

    /// <summary>A message somebody wrote to the bot in a private chat.</summary>
    public static string Private(long from, string fields)
    {
        string person = from == 11 ? Ivan : $$"""{"id":{{from}},"is_bot":false,"first_name":"Людина","last_name":"{{from}}"}""";
        string chat = $$"""{"id":{{from}},"type":"private","first_name":"Людина"}""";
        string date = Unix(Sample.At(14, 9, 0));
        return $$"""{"update_id":{{NextId()}},"message":{"message_id":{{NextId()}},"date":{{date}},"chat":{{chat}},"from":{{person}},{{fields}}""" + "}}";
    }

    public static string Command(long from, string text) => Private(from, $"\"text\":{JsonSerializer.Serialize(text)}");

    public static string BotAdded(long by, bool byBot = false, string chat = Group) => Membership(by, byBot, "left", "member", chat);

    public static string BotRemoved(long by, bool byBot = false) => Membership(by, byBot, "member", "left", Group);

    public static Update Parse(string json) => JsonSerializer.Deserialize<Update>(json, JsonBotAPI.Options)!;

    private static string Membership(long by, bool byBot, string was, string now, string chat)
    {
        string bot = """{"id":777,"is_bot":true,"first_name":"Архіватор"}""";
        string from = $$"""{"id":{{by}},"is_bot":{{(byBot ? "true" : "false")}},"first_name":"Хтось"}""";
        string date = Unix(Sample.At(14, 9, 0));
        string members = $$""" "old_chat_member":{"status":"{{was}}","user":{{bot}} },"new_chat_member":{"status":"{{now}}","user":{{bot}} }""";
        return $$"""{"update_id":{{NextId()}},"my_chat_member":{"chat":{{chat}},"from":{{from}},"date":{{date}},{{members}}""" + "}}";
    }

    private static int NextId() => Interlocked.Increment(ref _nextId);
}
