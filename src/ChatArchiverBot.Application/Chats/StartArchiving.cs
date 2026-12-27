using ChatArchiverBot.Application.Administration;
using ChatArchiverBot.Application.Monitoring;
using ChatArchiverBot.Domain.Chats;
using ChatArchiverBot.Domain.Monitoring;

namespace ChatArchiverBot.Application.Chats;

/// <summary>
/// Reads the registry of chats and the list of administrators. Until the registry is read the bot
/// must not take updates: it would not know which chats to archive.
/// </summary>
public sealed class StartArchiving
{
    private static readonly IncidentKey Corrupted = new(IncidentKind.RegistryCorrupted);
    private static readonly IncidentKey Unavailable = new(IncidentKind.RegistryUnavailable);
    private readonly ChatDirectory _directory;
    private readonly IncidentDesk _incidents;
    private readonly AdministratorDirectory _administrators;

    public StartArchiving(ChatDirectory directory, IncidentDesk incidents, AdministratorDirectory administrators)
    {
        _directory = directory;
        _incidents = incidents;
        _administrators = administrators;
    }

    /// <summary>Returns false when the registry cannot be trusted; the incident is already reported.</summary>
    /// <exception cref="RegistryUnavailableException">The registry is not known now; reported, and worth trying again later.</exception>
    public async Task<bool> ExecuteAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _directory.LoadAsync(cancellationToken);
        }
        catch (RegistryCorruptedException exception)
        {
            await _incidents.ReportAsync(Corrupted, exception.Message, cancellationToken);
            return false;
        }
        catch (RegistryUnavailableException exception)
        {
            await _incidents.ReportAsync(Unavailable, exception.Message, cancellationToken);
            throw;
        }

        await _directory.SaveAsync(cancellationToken);

        // Before the first update: whoever adds the bot to a chat is checked against this list.
        await _administrators.RefreshAsync(cancellationToken);
        await _incidents.ClearAsync(Corrupted, cancellationToken);
        await _incidents.ClearAsync(Unavailable, cancellationToken);
        return true;
    }
}
