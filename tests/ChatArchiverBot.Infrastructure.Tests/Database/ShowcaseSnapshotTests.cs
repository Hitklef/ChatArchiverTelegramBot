using ChatArchiverBot.Infrastructure.Database;

namespace ChatArchiverBot.Infrastructure.Tests.Database;

public sealed class ShowcaseSnapshotTests
{
    [Fact]
    public void Empty_showcase_is_the_rules_and_three_empty_sections()
    {
        string text = ShowcaseSnapshot.Compose([], [], []);

        Assert.StartsWith("# The showcase of chat-archiver", text, StringComparison.Ordinal);
        Assert.EndsWith("\n== view columns ==\n\n== view definitions ==\n\n== functions ==\n", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Views_and_functions_are_listed_in_the_order_given_with_unix_line_ends()
    {
        string text = ShowcaseSnapshot.Compose(
            [new ShowcaseColumn("v_messages", 1, "chat_id", "bigint"), new ShowcaseColumn("v_messages", 2, "sent_at", "timestamp with time zone")],
            [new ShowcaseView("v_messages", " SELECT chat_id,\r\n    sent_at\r\n   FROM archive.messages;")],
            ["CREATE OR REPLACE FUNCTION archive_api.search(q text)\r\n RETURNS bigint\r\n"]);

        Assert.DoesNotContain('\r', text);
        Assert.EndsWith(
            "\n== view columns ==\nv_messages\t1\tchat_id\tbigint\nv_messages\t2\tsent_at\ttimestamp with time zone\n"
            + "\n== view definitions ==\n-- v_messages\nSELECT chat_id,\n    sent_at\n   FROM archive.messages;\n\n"
            + "\n== functions ==\nCREATE OR REPLACE FUNCTION archive_api.search(q text)\n RETURNS bigint\n\n",
            text,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Snapshot_in_the_repository_has_unix_line_ends_and_the_rules_on_top()
    {
        string text = await ShowcaseFile.ReadAsync();

        Assert.DoesNotContain('\r', text);
        Assert.StartsWith(ShowcaseSnapshot.Compose([], [], []).Split("\n==")[0], text, StringComparison.Ordinal);
    }

    [Fact]
    public void Difference_names_the_first_line_that_changed_and_shows_both_texts()
    {
        string difference = ShowcaseFile.Difference("a\nb\nc\n", "a\nB\nc\n");

        Assert.Contains("first at line 2", difference, StringComparison.Ordinal);
        Assert.Contains("--- db/showcase.snapshot\na\nb\nc\n", difference, StringComparison.Ordinal);
        Assert.Contains("+++ the database\na\nB\nc\n", difference, StringComparison.Ordinal);
    }

    [Fact]
    public void Missing_schema_is_named_with_what_to_do_about_it()
    {
        string message = SchemaMissingException.For(["ops", "archive_api"]).Message;

        Assert.Contains("ops, archive_api", message, StringComparison.Ordinal);
        Assert.Contains("the role of the bot as their owner", message, StringComparison.Ordinal);
        Assert.Contains("--migrate", message, StringComparison.Ordinal);
    }
}
