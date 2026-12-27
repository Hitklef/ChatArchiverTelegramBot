namespace ChatArchiverBot.Infrastructure.Outbox;

/// <summary>How fetching one file ended: it is in the archive, or it never will be and why.</summary>
internal sealed record AttachmentOutcome(string Status, long? Size, string? Reason)
{
    public const string SavedStatus = "saved";
    public const string TooLargeStatus = "too_large";
    public const string FailedStatus = "failed";

    public bool IsSaved => Status == SavedStatus;

    public static AttachmentOutcome Saved(long size) => new(SavedStatus, size, null);

    public static AttachmentOutcome TooLarge(long size) => new(TooLargeStatus, size, null);

    public static AttachmentOutcome Failed(string reason) => new(FailedStatus, null, reason);
}
