namespace ChatArchiverBot.Domain.Archive;

public enum ServiceKind
{
    MemberJoined,
    MemberLeft,
    Pinned,
    NewTitle,
    Migrated,
    BotAdded,
    BotRemoved,
}
