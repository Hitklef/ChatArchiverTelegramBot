namespace ChatArchiverBot.Domain.Chats;

/// <summary>What is known about the end of the archiving of a chat: why, when, and by whom if anybody.</summary>
public sealed record ArchivingStop(StopReason Reason, UserId? By, string? ByName, DateTimeOffset At)
{
    /// <summary>The bot was removed. Without a person the name means nothing and is dropped.</summary>
    public static ArchivingStop RemovedBy(UserId? by, string? name, DateTimeOffset at) =>
        by is null
            ? new ArchivingStop(StopReason.RemovedByUnknown, null, null, at)
            : new ArchivingStop(StopReason.RemovedByUser, by, name, at);

    /// <summary>Nobody removed the bot in an update: a look at the chat found it gone.</summary>
    public static ArchivingStop Found(StopReason reason, DateTimeOffset at) => new(reason, null, null, at);

    /// <summary>Only the chat knows whether the person who removed the bot is the one who added it.</summary>
    internal ArchivingStop In(ArchivedChat chat) =>
        Reason == StopReason.RemovedByUser && By == chat.AddedBy ? this with { Reason = StopReason.RemovedByAdder } : this;
}
