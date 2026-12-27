namespace ChatArchiverBot.Application.Chats;

public sealed class RegistryCorruptedException : Exception
{
    public RegistryCorruptedException()
    {
    }

    public RegistryCorruptedException(string message)
        : base(message)
    {
    }

    public RegistryCorruptedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
