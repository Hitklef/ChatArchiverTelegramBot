namespace ChatArchiverBot.Domain.Archive;

/// <summary>The message an entry replies to, with enough of it to read the conversation without a lookup.</summary>
public sealed record ReplyReference(MessageId MessageId, DateTimeOffset? Date, string? SenderName, string? Snippet)
{
    public const int SnippetLength = 100;

    public static string? SnippetOf(string? text) =>
        text is null || text.Length <= SnippetLength ? text : text[..SnippetLength];
}
