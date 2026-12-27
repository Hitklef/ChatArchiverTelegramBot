using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Domain.Archive;

/// <summary>Something that happened to the chat itself rather than a message somebody wrote.</summary>
public sealed record ServiceNotice
{
    private ServiceNotice(ServiceKind kind)
    {
        Kind = kind;
    }

    public ServiceKind Kind { get; }

    /// <summary>Members who joined or the member who left.</summary>
    public IReadOnlyList<string> Names { get; private init; } = [];

    public string? Title { get; private init; }

    public ChatId? OldChatId { get; private init; }

    public ChatId? NewChatId { get; private init; }

    public static ServiceNotice MembersJoined(IReadOnlyList<string> names) =>
        new(ServiceKind.MemberJoined) { Names = names };

    public static ServiceNotice MemberLeft(string name) => new(ServiceKind.MemberLeft) { Names = [name] };

    public static ServiceNotice Pinned() => new(ServiceKind.Pinned);

    public static ServiceNotice NewTitle(string title) => new(ServiceKind.NewTitle) { Title = title };

    public static ServiceNotice Migrated(ChatId oldChatId, ChatId newChatId) =>
        new(ServiceKind.Migrated) { OldChatId = oldChatId, NewChatId = newChatId };

    public static ServiceNotice BotAdded() => new(ServiceKind.BotAdded);

    public static ServiceNotice BotRemoved() => new(ServiceKind.BotRemoved);
}
