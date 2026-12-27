namespace ChatArchiverBot.Host;

/// <summary>
/// The settings of the service, section <c>Archiver</c>. They come from environment variables
/// (<c>Archiver__BotToken</c>) or from a file outside the repository; nothing here has a secret
/// as its default.
/// </summary>
public sealed class ArchiverOptions
{
    public const string Section = "Archiver";

    /// <summary>The token of the bot. Never logged.</summary>
    public string BotToken { get; set; } = string.Empty;

    /// <summary>Telegram user ids of the people who may add the bot to a chat and who receive alerts.</summary>
    public IList<long> Administrators { get; } = [];

    /// <summary>The folder for the state of the bot itself: the registry of chats, the incident board, the queues not yet delivered.</summary>
    public string StateRoot { get; set; } = string.Empty;

    /// <summary>The connection string of the PostgreSQL database.</summary>
    public string Database { get; set; } = string.Empty;

    /// <summary>Where the queues are delivered: the archive.</summary>
    public StorageOptions Storage { get; } = new();

    public string TimeZone { get; set; } = "Europe/Kyiv";

    /// <summary>The longest name of a chat folder, in bytes of UTF-8.</summary>
    public int FolderNameBytes { get; set; } = 140;

    /// <summary>How long a problem that may pass by itself has to last before the administrators hear of it.</summary>
    public int AlertAfterMinutes { get; set; } = 5;

    /// <summary>How long a reader may fall behind before that counts as a problem at all.</summary>
    public int LagToleranceSeconds { get; set; } = 30;

    /// <summary>
    /// When to remind of an ongoing problem, in hours after its alert; afterwards once a day. Empty
    /// means after 1 and after 6 hours. The default is not written here because values from the
    /// settings are added to a list, not put in its place.
    /// </summary>
    public IList<int> ReminderHours { get; } = [];
}
