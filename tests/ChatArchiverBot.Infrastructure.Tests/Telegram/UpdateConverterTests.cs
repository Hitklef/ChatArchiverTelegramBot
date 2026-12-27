using ChatArchiverBot.Application.Administration;
using ChatArchiverBot.Application.Archiving;
using ChatArchiverBot.Domain.Archive;
using ChatArchiverBot.Domain.Chats;
using ChatArchiverBot.Infrastructure.Telegram;
using ChatArchiverBot.Infrastructure.Tests.Support;

namespace ChatArchiverBot.Infrastructure.Tests.Telegram;

public class UpdateConverterTests
{
    private static readonly DateTimeOffset At = Sample.At(14, 9, 14);

    [Fact]
    public void Text_message_of_a_group_becomes_an_entry()
    {
        GroupEntry update = Group(Updates.Text(4512, At, "Бетон привезли"));

        Assert.Equal("ЖК Соняшник", update.ChatTitle);
        Assert.Equal(EntryKey.ForMessage(Sample.Chat, new MessageId(4512)), update.Entry.Key);
        Assert.Equal(At, update.Entry.Date);
        Assert.Equal(new Sender(new UserId(11), "Іван Петренко", "ivan_p"), update.Entry.From);
        Assert.Equal((MessageKind.Text, "Бетон привезли"), (update.Entry.Content!.Kind, update.Entry.Content.Text));
    }

    [Theory]
    [InlineData("""{"id":-1005,"type":"channel","title":"Новини"}""")]
    public void Message_of_a_channel_is_ignored(string chat)
    {
        Assert.Null(UpdateConverter.Convert(Updates.Parse(Updates.Text(1, At, "привіт", chat))));
    }

    [Fact]
    public void Photo_of_an_album_keeps_its_album_caption_and_hidden_link()
    {
        string fields = """
            "media_group_id":"g1","caption":"Накладні тут",
            "caption_entities":[{"type":"text_link","offset":9,"length":3,"url":"https://example.com/n"},{"type":"bold","offset":0,"length":8}],
            "photo":[{"file_id":"small","file_unique_id":"s","width":90,"height":90,"file_size":1000},
                     {"file_id":"large","file_unique_id":"l","width":1280,"height":960,"file_size":90000}]
            """;

        MessageContent content = Group(Updates.Message(1, At, fields)).Entry.Content!;

        Assert.Equal((MessageKind.Photo, "g1", "Накладні тут"), (content.Kind, content.MediaGroup, content.Text));
        Assert.Equal(new AttachedFile(null, null, 90000, "l", "large"), content.File);
        Assert.Equal([new TextLink(9, 3, "https://example.com/n")], content.Links);
    }

    [Theory]
    [InlineData(""" "document":{"file_id":"f","file_unique_id":"u","file_name":"Кошторис.xlsx","mime_type":"application/x","file_size":188416}""", MessageKind.Document)]
    [InlineData(""" "animation":{"file_id":"f","file_unique_id":"u","width":1,"height":1,"duration":1,"file_name":"a.mp4"},"document":{"file_id":"f","file_unique_id":"u","file_name":"a.mp4"}""", MessageKind.Animation)]
    [InlineData(""" "video":{"file_id":"f","file_unique_id":"u","width":1,"height":1,"duration":1}""", MessageKind.Video)]
    [InlineData(""" "audio":{"file_id":"f","file_unique_id":"u","duration":1}""", MessageKind.Audio)]
    [InlineData(""" "voice":{"file_id":"f","file_unique_id":"u","duration":1}""", MessageKind.Voice)]
    [InlineData(""" "video_note":{"file_id":"f","file_unique_id":"u","length":1,"duration":1}""", MessageKind.VideoNote)]
    [InlineData(""" "sticker":{"file_id":"f","file_unique_id":"u","type":"regular","width":1,"height":1,"is_animated":false,"is_video":false,"emoji":"😀"}""", MessageKind.Sticker)]
    [InlineData(""" "location":{"latitude":50.4501,"longitude":30.5234}""", MessageKind.Location)]
    [InlineData(""" "contact":{"phone_number":"+380501234567","first_name":"Марія","last_name":"Бондар"}""", MessageKind.Contact)]
    [InlineData(""" "poll":{"id":"p","question":"Коли?","options":[{"persistent_id":"a","text":"Сьогодні","voter_count":0}],"total_voter_count":0,"is_closed":false,"is_anonymous":true,"type":"regular","allows_multiple_answers":false}""", MessageKind.Poll)]
    [InlineData(""" "dice":{"emoji":"🎲","value":3}""", MessageKind.Other)]
    public void Every_kind_of_content_is_recognised(string fields, MessageKind expected)
    {
        Assert.Equal(expected, Group(Updates.Message(1, At, fields)).Entry.Content!.Kind);
    }

    [Fact]
    public void Kind_the_archive_does_not_know_keeps_its_telegram_name()
    {
        Assert.Equal("dice", Group(Updates.Message(1, At, """ "dice":{"emoji":"🎲","value":3} """)).Entry.Content!.OtherKind);
    }

    [Fact]
    public void Reply_forward_and_topic_are_kept()
    {
        string fields = $$"""
            "text":"так","message_thread_id":12,"is_topic_message":true,
            "forward_origin":{"type":"hidden_user","date":1,"sender_user_name":"Петро Сидоренко"},
            "reply_to_message":{"message_id":7,"date":{{Updates.Unix(Sample.At(14, 9, 0))}},"chat":{{Updates.Group}},"from":{{Updates.Ivan}},"text":"Бетон привезли"}
            """;

        ArchiveEntry entry = Group(Updates.Message(8, At, fields)).Entry;

        Assert.Equal(12, entry.ThreadId);
        Assert.Equal(new ForwardOrigin("Петро Сидоренко"), entry.Content!.Forward);
        Assert.Equal(new ReplyReference(new MessageId(7), Sample.At(14, 9, 0), "Іван Петренко", "Бетон привезли"), entry.Content.Reply);
    }

    [Fact]
    public void Edit_is_dated_by_the_moment_of_the_edit()
    {
        string fields = $$""" "edit_date":{{Updates.Unix(Sample.At(14, 10, 2))}},"text":"нове" """;

        ArchiveEntry entry = Group(Updates.Message(4512, At, fields, kind: "edited_message")).Entry;

        Assert.Equal((EntryEvent.Edit, At, Sample.At(14, 10, 2)), (entry.Event, entry.Date, entry.OccurredAt));
    }

    [Theory]
    [InlineData(""" "new_chat_members":[{"id":20,"is_bot":false,"first_name":"Марія","last_name":"Бондар"},{"id":21,"is_bot":false,"first_name":"Петро"}]""", ServiceKind.MemberJoined, "Марія Бондар,Петро")]
    [InlineData(""" "left_chat_member":{"id":20,"is_bot":false,"first_name":"Марія"}""", ServiceKind.MemberLeft, "Марія")]
    [InlineData(""" "pinned_message":{"message_id":3,"date":1,"chat":{"id":-1001234,"type":"supergroup"}}""", ServiceKind.Pinned, "")]
    [InlineData(""" "new_chat_title":"ЖК Соняшник, секція 2" """, ServiceKind.NewTitle, "")]
    public void Service_message_becomes_a_service_entry(string fields, ServiceKind expected, string names)
    {
        ArchiveEntry entry = Group(Updates.Message(9, At, fields)).Entry;

        Assert.Equal((EntryEvent.Service, expected), (entry.Event, entry.Service!.Kind));
        Assert.Equal(names, string.Join(',', entry.Service.Names));
        Assert.Equal(EntryKey.ForMessage(Sample.Chat, new MessageId(9)), entry.Key);
    }

    [Fact]
    public void Both_halves_of_the_move_to_a_supergroup_have_one_key()
    {
        string oldGroup = """{"id":-55,"type":"group","title":"ЖК Соняшник"}""";

        ArchiveEntry leaving = Group(Updates.Message(1, At, """ "migrate_to_chat_id":-1001234 """, oldGroup)).Entry;
        ArchiveEntry arriving = Group(Updates.Message(1, At, """ "migrate_from_chat_id":-55 """)).Entry;

        Assert.Equal(leaving.Key, arriving.Key);
        Assert.Equal((new ChatId(-55), Sample.Chat), (arriving.Service!.OldChatId, arriving.Service.NewChatId));
    }

    [Theory]
    [InlineData(false, 1L)]
    [InlineData(true, null)]
    public void Change_of_the_bots_membership_names_who_did_it_unless_anonymous(bool byBot, long? expected)
    {
        var change = Assert.IsType<BotMembershipChange>(UpdateConverter.Convert(Updates.Parse(Updates.BotAdded(Updates.Admin, byBot))));

        Assert.Equal((Sample.Chat, "ЖК Соняшник", false, true), (change.ChatId, change.ChatTitle, change.WasMember, change.IsMember));
        Assert.Equal(expected, change.ChangedBy?.Value);
        Assert.Equal(byBot ? null : "Хтось", change.ChangedByName);
    }

    private static GroupEntry Group(string json) => Assert.IsType<GroupEntry>(UpdateConverter.Convert(Updates.Parse(json)));

    [Fact]
    public void Message_of_a_private_chat_is_for_the_administration_and_never_an_entry()
    {
        var message = Assert.IsType<PrivateMessage>(UpdateConverter.Convert(Updates.Parse(Updates.Private(11, "\"text\":\"/admins\""))));

        Assert.Equal((new UserId(11), "Іван Петренко", "/admins"), (message.From, message.FromName, message.Text));
        Assert.Null(message.Shared);
    }

    [Fact]
    public void Chosen_user_comes_with_the_number_of_the_request_and_the_name()
    {
        string shared = """ "users_shared":{"request_id":7,"users":[{"user_id":42,"first_name":"Олена","last_name":"Коваль","username":"olena_k"}]} """;

        var message = Assert.IsType<PrivateMessage>(UpdateConverter.Convert(Updates.Parse(Updates.Private(11, shared))));

        Assert.Equal(new SharedUser(7, new UserId(42), "Олена Коваль"), message.Shared);
        Assert.Null(message.Text);
    }

    [Fact]
    public void Chosen_user_without_a_name_is_still_chosen()
    {
        string shared = """ "users_shared":{"request_id":7,"users":[{"user_id":42}]} """;

        var message = Assert.IsType<PrivateMessage>(UpdateConverter.Convert(Updates.Parse(Updates.Private(11, shared))));

        Assert.Equal(new SharedUser(7, new UserId(42), null), message.Shared);
    }
}
