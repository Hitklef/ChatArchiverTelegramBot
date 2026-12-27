namespace ChatArchiverBot.Domain.Chats;

/// <summary>
/// Who may add the bot to a chat, gets alerts and manages administrators. Two kinds: super
/// administrators from the server settings, whom nobody sees in a list and nobody can remove or
/// choose, and administrators added by other administrators. Never changes: a change is a new list.
/// </summary>
public sealed class Administrators
{
    private readonly HashSet<UserId> _super;
    private readonly List<Administrator> _stored;
    private readonly List<Administrator> _visible;

    public Administrators(IEnumerable<UserId> super)
        : this(super, [])
    {
    }

    /// <summary>A stored administrator who is also a super administrator stays hidden: the settings win.</summary>
    public Administrators(IEnumerable<UserId> super, IEnumerable<Administrator> added)
    {
        ArgumentNullException.ThrowIfNull(added);
        _super = [.. super];
        _stored =
        [
            .. added.DistinctBy(administrator => administrator.Id)
                .OrderBy(administrator => administrator.AddedAt)
                .ThenBy(administrator => administrator.Id.Value),
        ];
        _visible = [.. _stored.Where(administrator => !_super.Contains(administrator.Id))];
    }

    public IReadOnlyCollection<UserId> Super => _super;

    /// <summary>Every stored row, also of somebody the settings now name a super administrator: what a copy must keep.</summary>
    public IReadOnlyList<Administrator> Stored => _stored;

    /// <summary>The administrators a list may show.</summary>
    public IReadOnlyList<Administrator> Visible => _visible;

    /// <summary>Everybody, super administrators included: for rights and for alerts, never for showing.</summary>
    public IReadOnlyCollection<UserId> Members => [.. _super, .. _visible.Select(administrator => administrator.Id)];

    public bool Contains(UserId user) => _super.Contains(user) || Find(user) is not null;

    public Administrator? Find(UserId user) => _visible.Find(administrator => administrator.Id == user);

    /// <summary>What adding the candidate would be; <see cref="AdditionOutcome.Added"/> means it may be done.</summary>
    public AdditionOutcome CheckAddition(UserId actor, UserId candidate)
    {
        if (candidate.Value <= 0 || candidate == actor || _super.Contains(candidate))
        {
            return AdditionOutcome.NotAllowed;
        }

        return Find(candidate) is null ? AdditionOutcome.Added : AdditionOutcome.AlreadyThere;
    }

    /// <summary>What removing the target would be; <see cref="RemovalOutcome.Removed"/> means it may be done.</summary>
    public RemovalOutcome CheckRemoval(UserId actor, UserId target)
    {
        if (Find(target) is null)
        {
            return RemovalOutcome.NotFound;
        }

        return target == actor ? RemovalOutcome.Self : RemovalOutcome.Removed;
    }

    public Administrators With(Administrator added) => new(_super, [.. _stored, added]);

    public Administrators Without(UserId removed) => new(_super, _stored.Where(administrator => administrator.Id != removed));

    /// <summary>The same super administrators with another stored list.</summary>
    public Administrators WithStored(IEnumerable<Administrator> stored) => new(_super, stored);
}
