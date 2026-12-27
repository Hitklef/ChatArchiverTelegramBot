using ChatArchiverBot.Application.Administration;
using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Application.Tests.Fakes;

/// <summary>The administrators as the database keeps them, with the history of changes.</summary>
internal sealed class InMemoryAdministrators : IAdministratorStore
{
    public List<Administrator> Rows { get; } = [];

    public List<string> Changes { get; } = [];

    public bool IsDown { get; set; }

    /// <summary>Fails with something nobody expected, to see that a command never breaks the batch.</summary>
    public bool IsBroken { get; set; }

    public bool LosesAnswer { get; set; }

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
        Changes.Add($"added {administrator.Id} by {administrator.AddedBy}");
        return LoseAnswer();
    }

    public Task<bool> RemoveAsync(Administrator administrator, UserId removedBy, DateTimeOffset removedAt, CancellationToken cancellationToken)
    {
        Check();
        if (Rows.RemoveAll(row => row.Id == administrator.Id) == 0)
        {
            return Task.FromResult(false);
        }

        Changes.Add($"removed {administrator.Id} by {removedBy}");
        return LoseAnswer();
    }

    /// <summary>The change is stored, and the connection breaks before the answer arrives.</summary>
    private Task<bool> LoseAnswer()
    {
        if (!LosesAnswer)
        {
            return Task.FromResult(true);
        }

        LosesAnswer = false;
        throw new AdministratorsUnavailableException("the connection broke after the commit");
    }

    private void Check()
    {
        if (IsBroken)
        {
            throw new InvalidOperationException("nobody expected this");
        }

        if (IsDown)
        {
            throw new AdministratorsUnavailableException("the database does not answer");
        }
    }
}

/// <summary>The copy of the list on disk.</summary>
internal sealed class InMemoryAdministratorCopy : IAdministratorCopy
{
    public IReadOnlyList<Administrator>? Stored { get; set; }

    public bool FailsToWrite { get; set; }

    public int Writes { get; private set; }

    public Task<IReadOnlyList<Administrator>?> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(Stored);

    public Task WriteAsync(IReadOnlyList<Administrator> administrators, CancellationToken cancellationToken)
    {
        if (FailsToWrite)
        {
            throw new IOException("disk full");
        }

        Writes++;
        Stored = [.. administrators];
        return Task.CompletedTask;
    }

    public bool FailsToDiscard { get; set; }

    public bool Discard()
    {
        if (FailsToDiscard)
        {
            return false;
        }

        Stored = null;
        return true;
    }
}

/// <summary>What the bot said in private chats, and to whom.</summary>
internal sealed class RecordingPrivateChat : IPrivateChat
{
    public List<(UserId To, string Text)> Sent { get; } = [];

    public List<(UserId To, int RequestId)> Asked { get; } = [];

    /// <summary>People who never started the bot: a message to them does not arrive.</summary>
    public HashSet<UserId> Unreachable { get; } = [];

    public Task<bool> SendAsync(UserId person, string text, CancellationToken cancellationToken)
    {
        if (Unreachable.Contains(person))
        {
            return Task.FromResult(false);
        }

        Sent.Add((person, text));
        return Task.FromResult(true);
    }

    public Task<bool> AskForUserAsync(UserId person, string text, string button, int requestId, CancellationToken cancellationToken)
    {
        Asked.Add((person, requestId));
        return Task.FromResult(true);
    }

    public IEnumerable<string> To(UserId person) => Sent.Where(sent => sent.To == person).Select(sent => sent.Text);
}
