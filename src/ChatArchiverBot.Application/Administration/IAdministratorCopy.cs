using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Application.Administration;

/// <summary>The copy of the list beside the bot: what it starts with while the store does not answer.</summary>
public interface IAdministratorCopy
{
    /// <summary>Returns null when there is no copy or it cannot be read; never throws for that.</summary>
    Task<IReadOnlyList<Administrator>?> ReadAsync(CancellationToken cancellationToken);

    /// <exception cref="IOException">The copy was not written.</exception>
    Task WriteAsync(IReadOnlyList<Administrator> administrators, CancellationToken cancellationToken);

    /// <summary>
    /// Removes the copy, so that an old one gives nobody back a right that was taken. Never throws;
    /// returns false when a copy is still there.
    /// </summary>
    bool Discard();
}
