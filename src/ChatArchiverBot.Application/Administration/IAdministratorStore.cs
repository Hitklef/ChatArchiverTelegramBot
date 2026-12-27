using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Application.Administration;

/// <summary>The administrators where they are kept for good, with the history of who changed the list.</summary>
public interface IAdministratorStore
{
    /// <exception cref="AdministratorsUnavailableException">The list cannot be read now.</exception>
    Task<IReadOnlyList<Administrator>> ReadAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Stores the administrator and the record of the change together, or neither. Returns false, and
    /// records nothing, when the administrator was already stored.
    /// </summary>
    /// <exception cref="AdministratorsUnavailableException">Nothing was stored.</exception>
    Task<bool> AddAsync(Administrator administrator, CancellationToken cancellationToken);

    /// <summary>
    /// Removes the administrator and records the change together, or neither. Returns false, and
    /// records nothing, when nobody with this number was stored.
    /// </summary>
    /// <exception cref="AdministratorsUnavailableException">Nothing was removed.</exception>
    Task<bool> RemoveAsync(Administrator administrator, UserId removedBy, DateTimeOffset removedAt, CancellationToken cancellationToken);
}
