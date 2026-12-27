using System.Text;
using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Domain.Tests.Chats;

public class FolderNameTests
{
    private const int Limit = 140;

    [Theory]
    [InlineData("ЖК Соняшник", "ЖК Соняшник")]
    [InlineData("a/b\\c:d*e?f\"g<h>i|j", "a_b_c_d_e_f_g_h_i_j")]
    [InlineData("  .Об'єкт 5.  ", "Об'єкт 5")]
    [InlineData("..\\..\\etc", "___etc")]
    [InlineData("a..b", "a_b")]
    [InlineData("line\nbreak\ttab", "line_break_tab")]
    [InlineData("CON", "_CON")]
    [InlineData("com1.txt", "_com1.txt")]
    [InlineData("_index", "__index")]
    [InlineData("_INDEX", "__INDEX")]
    public void From_UnsafeTitle_IsMadeSafe(string title, string expected)
    {
        Assert.Equal(expected, FolderName.From(title, Limit).Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("...")]
    [InlineData(" . . ")]
    public void From_NothingUsable_GivesFallback(string title)
    {
        Assert.Equal(FolderName.Fallback, FolderName.From(title, Limit).Value);
    }

    [Fact]
    public void From_LongCyrillicTitle_IsCutByBytesOnCharacterBoundary()
    {
        string title = new('ж', 100);

        string value = FolderName.From(title, Limit).Value;

        Assert.Equal(70, value.Length);
        Assert.Equal(Limit, Encoding.UTF8.GetByteCount(value));
    }

    [Fact]
    public void From_CutLeavesTrailingSpace_SpaceIsTrimmed()
    {
        string title = new string('a', 19) + " " + new string('b', 30);

        Assert.Equal(new string('a', 19), FolderName.From(title, 20).Value);
    }

    [Fact]
    public void From_EmojiAtTheLimit_IsNotSplit()
    {
        string value = FolderName.From("abcdefghijklmnop😀", 19).Value;

        Assert.Equal("abcdefghijklmnop", value);
    }

    [Fact]
    public void WithNumber_LongName_StaysWithinLimit()
    {
        FolderName name = FolderName.From(new string('ж', 100), Limit);

        FolderName numbered = name.WithNumber(12, Limit);

        Assert.EndsWith(" (12)", numbered.Value, StringComparison.Ordinal);
        Assert.True(Encoding.UTF8.GetByteCount(numbered.Value) <= Limit);
    }

    [Fact]
    public void Equals_DifferentLetterCase_IsTheSameFolder()
    {
        Assert.Equal(FolderName.From("Склад", Limit), FolderName.From("СКЛАД", Limit));
        Assert.Equal(FolderName.From("Склад", Limit).GetHashCode(), FolderName.From("СКЛАД", Limit).GetHashCode());
    }

    [Theory]
    [InlineData("../secret")]
    [InlineData("a/b")]
    [InlineData("CON")]
    [InlineData("_index")]
    [InlineData(" padded ")]
    [InlineData("")]
    [InlineData(null)]
    public void Parse_UnsafeStoredName_IsRejected(string? stored)
    {
        Assert.Null(FolderName.Parse(stored));
    }

    [Theory]
    [InlineData("ЖК Соняшник (2)")]
    [InlineData("__index")]
    public void Parse_SafeStoredName_IsAccepted(string stored)
    {
        Assert.Equal(stored, FolderName.Parse(stored)?.Value);
    }
}
