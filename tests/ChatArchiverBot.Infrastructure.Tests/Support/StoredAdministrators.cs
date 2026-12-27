using ChatArchiverBot.Application.Administration;
using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Infrastructure.Tests.Support;

/// <summary>The administrators as the database keeps them, standing in for the database.</summary>
internal sealed class StoredAdministrators : IAdministratorStore
{
    public List<Administrator> Rows { get; } = [];

    public bool IsDown { get; set; }

    public Task<IReadOnlyList<Administrator>> ReadAsync(CancellationToken cancellationToken)
    {
        Check();
        return Task.FromResult<IReadOnlyList<Administrator>>([.. Rows]);
    }

    public Task<bool> AddAsync(Administrator administrator, CancellationToken cancellationToken)
    {
        Check();
        if (Rows.Exists(row => row.Id == administrator.Id))
        {
            return Task.FromResult(false);
        }

        Rows.Add(administrator);
        return Task.FromResult(true);
    }

    public Task<bool> RemoveAsync(Administrator administrator, UserId removedBy, DateTimeOffset removedAt, CancellationToken cancellationToken)
    {
        Check();
        return Task.FromResult(Rows.RemoveAll(row => row.Id == administrator.Id) > 0);
    }

    private void Check()
    {
        if (IsDown)
        {
            throw new AdministratorsUnavailableException("the database does not answer");
        }
    }
}
