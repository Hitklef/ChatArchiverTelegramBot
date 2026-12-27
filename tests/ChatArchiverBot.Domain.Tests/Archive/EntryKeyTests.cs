using ChatArchiverBot.Domain.Archive;
using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Domain.Tests.Archive;

public class EntryKeyTests
{
    private static readonly ChatId Chat = new(-100);
    private static readonly MessageId Message = new(4512);
    private static readonly DateTimeOffset At = new(2026, 12, 14, 7, 14, 5, TimeSpan.Zero);
    private static readonly Sender Ivan = new(new UserId(111), "Іван Петренко", "ivan_p");

    [Fact]
    public void Message_AndServiceMessage_AreKeyedByChatAndMessageNumber()
    {
        ArchiveEntry message = ArchiveEntry.Message(Chat, Message, At, Ivan, MessageContent.OfText("a", []));
        ArchiveEntry service = ArchiveEntry.ServiceMessage(Chat, Message, At, Ivan, ServiceNotice.Pinned());

        Assert.Equal("m:-100:4512", message.Key.Value);
        Assert.Equal(message.Key, service.Key);
    }

    [Fact]
    public void Edit_TwoEditsInOneSecond_HaveDifferentKeys()
    {
        ArchiveEntry first = ArchiveEntry.Edit(Chat, Message, At, At.AddMinutes(1), Ivan, MessageContent.OfText("3 машини", []));
        ArchiveEntry second = ArchiveEntry.Edit(Chat, Message, At, At.AddMinutes(1), Ivan, MessageContent.OfText("4 машини", []));
        ArchiveEntry repeat = ArchiveEntry.Edit(Chat, Message, At, At.AddMinutes(1), Ivan, MessageContent.OfText("4 машини", []));

        Assert.NotEqual(first.Key, second.Key);
        Assert.Equal(second.Key, repeat.Key);
        Assert.StartsWith("e:-100:4512:", first.Key.Value, StringComparison.Ordinal);
    }

    [Fact]
    public void BotStatus_IsKeyedByChatKindAndTime()
    {
        ArchiveEntry added = ArchiveEntry.BotStatus(Chat, At, ServiceNotice.BotAdded());
        ArchiveEntry removed = ArchiveEntry.BotStatus(Chat, At, ServiceNotice.BotRemoved());

        Assert.Equal($"s:-100:BotAdded:{At.ToUnixTimeSeconds()}", added.Key.Value);
        Assert.NotEqual(added.Key, removed.Key);
    }

    [Fact]
    public void Migration_BothTelegramMessages_GiveTheSameKey()
    {
        var oldChat = new ChatId(-10);
        var newChat = new ChatId(-1001);

        ArchiveEntry fromOldChat = ArchiveEntry.Migration(oldChat, new MessageId(7), At, oldChat, newChat);
        ArchiveEntry fromNewChat = ArchiveEntry.Migration(newChat, new MessageId(1), At, oldChat, newChat);

        Assert.Equal(fromOldChat.Key, fromNewChat.Key);
    }

    [Fact]
    public void OccurredAt_Edit_IsTheEditTime()
    {
        ArchiveEntry edit = ArchiveEntry.Edit(Chat, Message, At, At.AddHours(1), Ivan, MessageContent.OfText("a", []));

        Assert.Equal(At.AddHours(1), edit.OccurredAt);
    }
}
