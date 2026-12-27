using ChatArchiverBot.Domain.Archive;
using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Domain.Tests.Archive;

public class AttachmentPathTests
{
    private static readonly TimeZoneInfo Kyiv = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");
    private static readonly ChatId Chat = new(-100);
    private static readonly ArchiveMonth December = new(2026, 12);
    private static readonly DateTimeOffset At = new(2026, 12, 14, 7, 14, 5, TimeSpan.Zero);
    private static readonly Sender Ivan = new(new UserId(111), "Іван Петренко", "ivan_p");

    [Theory]
    [InlineData(MessageKind.Photo, "Фото")]
    [InlineData(MessageKind.Document, "Документи")]
    [InlineData(MessageKind.Video, "Відео")]
    [InlineData(MessageKind.Audio, "Аудіо")]
    [InlineData(MessageKind.Voice, "Голосові")]
    [InlineData(MessageKind.VideoNote, "Відеоповідомлення")]
    [InlineData(MessageKind.Animation, "Анімації")]
    public void Every_kind_of_file_has_a_folder_of_its_own(MessageKind kind, string folder)
    {
        string? path = PathOf(kind, "звіт.pdf");

        Assert.Equal($"{folder}/2026-12/звіт (15).pdf", path);
    }

    [Fact]
    public void Name_is_the_original_name_with_the_number_of_the_message()
    {
        Assert.Equal("Документи/2026-12/Договір 2.12.26 sign (15).pdf", PathOf(MessageKind.Document, "Договір 2.12.26 sign.pdf"));
    }

    [Fact]
    public void File_without_a_name_is_named_by_the_local_time_of_its_message()
    {
        Assert.Equal("Фото/2026-12/2026-12-14_09-14-05 (15).jpg", PathOf(MessageKind.Photo, null));
    }

    [Theory]
    [InlineData(MessageKind.Photo, null, ".jpg")]
    [InlineData(MessageKind.Video, null, ".mp4")]
    [InlineData(MessageKind.Animation, null, ".mp4")]
    [InlineData(MessageKind.VideoNote, null, ".mp4")]
    [InlineData(MessageKind.Voice, null, ".ogg")]
    [InlineData(MessageKind.Audio, null, ".mp3")]
    [InlineData(MessageKind.Document, null, ".bin")]
    [InlineData(MessageKind.Document, "application/pdf", ".pdf")]
    [InlineData(MessageKind.Video, "video/quicktime", ".mov")]
    [InlineData(MessageKind.Audio, "AUDIO/OGG", ".ogg")]
    public void File_without_an_extension_gets_one_from_its_type_or_its_kind(MessageKind kind, string? mime, string extension)
    {
        string path = For(Message(kind, new AttachedFile(null, mime, 10, "u", "f")))!;

        Assert.EndsWith($" (15){extension}", path, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("../../etc/passwd", "passwd (15).bin")]
    [InlineData("C:\\Users\\a\\звіт.docx", "звіт (15).docx")]
    [InlineData("a<b>c:d\"e|f?g*h.txt", "a_b_c_d_e_f_g_h (15).txt")]
    [InlineData("  .прихований.  ", "прихований (15).bin")]
    [InlineData("рядок\nдругий\t.pdf", "рядок_другий_ (15).pdf")]
    [InlineData("архів.tar.gz", "архів.tar (15).gz")]
    [InlineData("без розширення", "без розширення (15).bin")]
    [InlineData("дивне.розширення зі словами", "дивне.розширення зі словами (15).bin")]
    [InlineData("...", "2026-12-14_09-14-05 (15).bin")]
    [InlineData("/", "2026-12-14_09-14-05 (15).bin")]
    public void Name_cannot_point_outside_its_folder_or_break_a_file_system(string original, string expected)
    {
        Assert.Equal($"Документи/2026-12/{expected}", PathOf(MessageKind.Document, original));
    }

    [Theory]
    [InlineData("文")]
    [InlineData("😀")]
    public void Long_name_in_any_script_fits_the_255_bytes_a_disk_allows_for_a_name(string letter)
    {
        string original = string.Concat(Enumerable.Repeat(letter, 300)) + ".pdf";

        string name = PathOf(MessageKind.Document, original)!.Split('/')[^1];

        Assert.InRange(System.Text.Encoding.UTF8.GetByteCount(name), 150, 200);
        Assert.StartsWith(letter, name, StringComparison.Ordinal);
        Assert.DoesNotContain('\uFFFD', name);
        Assert.EndsWith(" (15).pdf", name, StringComparison.Ordinal);
    }

    [Fact]
    public void Long_name_is_cut_and_keeps_its_extension_and_its_number()
    {
        string path = PathOf(MessageKind.Document, new string('я', 300) + ".pdf")!;

        Assert.Equal($"Документи/2026-12/{new string('я', 80)} (15).pdf", path);
    }

    [Fact]
    public void Cut_never_leaves_half_of_a_character()
    {
        string path = PathOf(MessageKind.Document, new string('a', 79) + "😀😀.pdf")!;

        Assert.Equal($"Документи/2026-12/{new string('a', 79)} (15).pdf", path);
    }

    [Fact]
    public void Same_name_in_two_messages_gives_two_files()
    {
        string? first = For(Message(MessageKind.Document, File("акт.pdf"), id: 15));
        string? second = For(Message(MessageKind.Document, File("акт.pdf"), id: 16));

        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Message_numbers_that_start_again_after_a_migration_do_not_share_a_file()
    {
        ArchiveEntry entry = Message(MessageKind.Document, File("акт.pdf"));

        Assert.Equal("Документи/2026-12/акт (15).pdf", AttachmentPath.For(entry, December, 1, Kyiv));
        Assert.Equal("Документи/2026-12/акт (15-2).pdf", AttachmentPath.For(entry, December, 2, Kyiv));
    }

    [Fact]
    public void Edit_names_the_file_itself_so_the_first_file_is_never_written_over()
    {
        ArchiveEntry caption = Edit(new AttachedFile("акт.pdf", null, 10, "AgAD-x_1", "f"));
        ArchiveEntry replaced = Edit(new AttachedFile("акт.pdf", null, 10, "AgAD-y_2", "f2"));

        Assert.Equal("Документи/2026-12/акт (15 ред AgAD-x_1).pdf", For(caption));
        Assert.Equal("Документи/2026-12/акт (15 ред AgAD-y_2).pdf", For(replaced));
        Assert.Equal(For(caption), For(Edit(new AttachedFile("акт.pdf", null, 10, "AgAD-x_1", "f"))));
    }

    [Fact]
    public void Month_of_the_folder_is_the_month_the_entry_is_filed_under()
    {
        ArchiveEntry entry = Message(MessageKind.Document, File("акт.pdf"));

        Assert.StartsWith("Документи/2027-01/", AttachmentPath.For(entry, new ArchiveMonth(2027, 1), 1, Kyiv), StringComparison.Ordinal);
    }

    [Fact]
    public void Sticker_and_text_have_no_place_because_nothing_is_fetched_for_them()
    {
        ArchiveEntry sticker = ArchiveEntry.Message(Chat, new MessageId(15), At, Ivan, MessageContent.OfSticker("😀", File(null)));
        ArchiveEntry text = ArchiveEntry.Message(Chat, new MessageId(15), At, Ivan, MessageContent.OfText("a", []));

        Assert.Null(For(sticker));
        Assert.Null(For(text));
    }

    [Fact]
    public void Place_is_carried_by_the_entry_and_nothing_else_changes()
    {
        ArchiveEntry entry = Message(MessageKind.Document, File("акт.pdf"));

        ArchiveEntry placed = entry.StoredAt("Документи/2026-12/акт (15).pdf");

        Assert.Equal("Документи/2026-12/акт (15).pdf", placed.Content!.File!.Path);
        Assert.Equal(entry.Key, placed.Key);
        Assert.Null(entry.Content!.File!.Path);
    }

    private static AttachedFile File(string? name) => new(name, null, 10, "unique", "file-id");

    private static ArchiveEntry Message(MessageKind kind, AttachedFile file, long id = 15) =>
        ArchiveEntry.Message(Chat, new MessageId(id), At, Ivan, MessageContent.OfAttachment(kind, file, null, []));

    private static ArchiveEntry Edit(AttachedFile file) =>
        ArchiveEntry.Edit(
            Chat, new MessageId(15), At, At.AddMinutes(5), Ivan, MessageContent.OfAttachment(MessageKind.Document, file, "підпис", []));

    private static string? For(ArchiveEntry entry) => AttachmentPath.For(entry, December, 1, Kyiv);

    private static string? PathOf(MessageKind kind, string? name) => For(Message(kind, File(name)));
}
