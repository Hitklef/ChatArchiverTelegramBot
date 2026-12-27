namespace ChatArchiverBot.Application.Chats;

/// <summary>
/// The registry file is gone and its copy cannot be read now. Not the same as an empty registry:
/// starting empty would drop the messages of every chat the bot is in. An input-output failure,
/// so a batch that meets it is not confirmed and comes again.
/// </summary>
public sealed class RegistryUnavailableException : IOException
{
    public RegistryUnavailableException()
    {
    }

    public RegistryUnavailableException(string message)
        : base(message)
    {
    }

    public RegistryUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
