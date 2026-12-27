using ChatArchiverBot.Domain.Archive;

namespace ChatArchiverBot.Infrastructure.Files;

/// <summary>The words of jsonl format version 1 for the kinds of the domain.</summary>
internal static class EntryNames
{
    private static readonly Dictionary<string, MessageKind> Kinds =
        Enum.GetValues<MessageKind>().ToDictionary(Of, kind => kind, StringComparer.Ordinal);

    private static readonly Dictionary<string, ServiceKind> ServiceKinds =
        Enum.GetValues<ServiceKind>().ToDictionary(Of, kind => kind, StringComparer.Ordinal);

    public static string Of(EntryEvent entryEvent) => entryEvent switch
    {
        EntryEvent.Message => "message",
        EntryEvent.Edit => "edit",
        _ => "service",
    };

    public static string Of(MessageKind kind) => kind switch
    {
        MessageKind.Text => "text",
        MessageKind.Photo => "photo",
        MessageKind.Document => "document",
        MessageKind.Video => "video",
        MessageKind.Audio => "audio",
        MessageKind.Voice => "voice",
        MessageKind.VideoNote => "video_note",
        MessageKind.Animation => "animation",
        MessageKind.Sticker => "sticker",
        MessageKind.Location => "location",
        MessageKind.Contact => "contact",
        MessageKind.Poll => "poll",
        _ => "other",
    };

    public static string Of(ServiceKind kind) => kind switch
    {
        ServiceKind.MemberJoined => "member_joined",
        ServiceKind.MemberLeft => "member_left",
        ServiceKind.Pinned => "pinned",
        ServiceKind.NewTitle => "new_title",
        ServiceKind.Migrated => "migrated",
        ServiceKind.BotAdded => "bot_added",
        _ => "bot_removed",
    };

    public static MessageKind MessageKindOf(string? name) => Kinds[name ?? string.Empty];

    public static ServiceKind ServiceKindOf(string? name) => ServiceKinds[name ?? string.Empty];
}
