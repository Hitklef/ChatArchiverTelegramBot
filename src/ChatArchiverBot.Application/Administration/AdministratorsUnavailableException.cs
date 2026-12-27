namespace ChatArchiverBot.Application.Administration;

/// <summary>The stored list of administrators cannot be read or changed now.</summary>
public sealed class AdministratorsUnavailableException : Exception
{
    public AdministratorsUnavailableException()
    {
    }

    public AdministratorsUnavailableException(string message)
        : base(message)
    {
    }

    public AdministratorsUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
