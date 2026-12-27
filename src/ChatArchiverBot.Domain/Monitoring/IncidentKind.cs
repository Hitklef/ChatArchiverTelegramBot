namespace ChatArchiverBot.Domain.Monitoring;

public enum IncidentKind
{
    TokenConflict,
    DiskWriteFailed,
    RegistryCorrupted,
    RegistryUnavailable,
    UnregisteredChat,
    TelegramUnreachable,
    DatabaseUnavailable,
    ArchiveLagging,
    AttachmentsLagging,
    EventHandlerFailing,
}
