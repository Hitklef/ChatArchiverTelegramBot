using ChatArchiverBot.Application.Administration;
using ChatArchiverBot.Application.Tests.Fakes;
using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Application.Tests.Administration;

public class AdministratorDirectoryTests
{
    private static readonly Administrator Olena = new(new UserId(42), "Олена", Bench.Admin, Bench.Start);
    private static readonly Administrator Petro = new(new UserId(43), "Петро", Bench.Admin, Bench.Start.AddMinutes(1));

    [Fact]
    public async Task Before_anything_is_read_only_the_super_administrators_are_known()
    {
        using var bench = new Bench();
        bench.AdminStore.Rows.Add(Olena);

        Assert.True(bench.Administrators.Current.Contains(Bench.Admin));
        Assert.False(bench.Administrators.Current.Contains(Olena.Id));
        await bench.Administrators.RefreshAsync(CancellationToken.None);
        Assert.True(bench.Administrators.Current.Contains(Olena.Id));
    }

    [Fact]
    public async Task Start_reads_the_database_and_renews_the_copy()
    {
        using var bench = new Bench();
        bench.AdminStore.Rows.Add(Olena);
        bench.AdminCopy.Stored = [Petro];

        await bench.Starter.ExecuteAsync(CancellationToken.None);

        Assert.Equal([Olena], bench.Administrators.Current.Visible);
        Assert.Equal([Olena], bench.AdminCopy.Stored);
    }

    [Fact]
    public async Task Start_without_the_database_takes_the_copy_and_the_database_wins_when_it_is_back()
    {
        using var bench = new Bench();
        bench.AdminStore.Rows.Add(Olena);
        bench.AdminCopy.Stored = [Petro];
        bench.AdminStore.IsDown = true;

        await bench.Starter.ExecuteAsync(CancellationToken.None);
        Administrators fromCopy = bench.Administrators.Current;
        bench.AdminStore.IsDown = false;
        await bench.Administrators.RefreshAsync(CancellationToken.None);

        Assert.Equal([Petro], fromCopy.Visible);
        Assert.Equal([Olena], bench.Administrators.Current.Visible);
    }

    [Fact]
    public async Task Start_without_the_database_and_without_a_copy_knows_the_super_administrators()
    {
        using var bench = new Bench();
        bench.AdminStore.IsDown = true;

        Assert.True(await bench.Starter.ExecuteAsync(CancellationToken.None));

        Assert.Empty(bench.Administrators.Current.Visible);
        Assert.True(bench.Administrators.Current.Contains(Bench.Admin));
    }

    [Fact]
    public async Task Database_that_goes_away_later_leaves_the_list_as_it_is_and_the_copy_untouched()
    {
        using var bench = new Bench();
        bench.AdminStore.Rows.Add(Olena);
        await bench.Administrators.RefreshAsync(CancellationToken.None);
        bench.AdminStore.IsDown = true;
        bench.AdminCopy.Stored = [Petro];

        await bench.Administrators.RefreshAsync(CancellationToken.None);

        Assert.Equal([Olena], bench.Administrators.Current.Visible);
        Assert.Equal([Petro], bench.AdminCopy.Stored);
    }

    [Fact]
    public async Task Change_made_in_the_database_itself_arrives_with_the_next_refresh()
    {
        using var bench = new Bench();
        await bench.Administrators.RefreshAsync(CancellationToken.None);
        bench.AdminStore.Rows.Add(Olena);

        await bench.Administrators.RefreshAsync(CancellationToken.None);
        bench.AdminStore.Rows.Clear();
        await bench.Administrators.RefreshAsync(CancellationToken.None);

        Assert.False(bench.Administrators.Current.Contains(Olena.Id));
        Assert.Empty(bench.AdminCopy.Stored!);
    }

    [Fact]
    public async Task Unchanged_list_is_not_written_to_the_copy_again()
    {
        using var bench = new Bench();
        bench.AdminStore.Rows.Add(Olena);

        await bench.Administrators.RefreshAsync(CancellationToken.None);
        await bench.Administrators.RefreshAsync(CancellationToken.None);
        await bench.Administrators.RefreshAsync(CancellationToken.None);

        Assert.Equal(1, bench.AdminCopy.Writes);
    }

    [Fact]
    public async Task Removal_whose_copy_cannot_be_written_is_in_force_and_no_copy_is_left()
    {
        using var bench = new Bench();
        await bench.Administrators.AddAsync(Bench.Admin, Olena, CancellationToken.None);
        bench.AdminCopy.FailsToWrite = true;

        Removal removal = await bench.Administrators.RemoveAsync(Bench.Admin, Olena.Id, Bench.Start, CancellationToken.None);

        Assert.Equal(RemovalOutcome.Removed, removal.Outcome);
        Assert.False(bench.Administrators.Current.Contains(Olena.Id));
        Assert.Null(bench.AdminCopy.Stored);
    }

    [Fact]
    public async Task Changes_and_refreshes_at_the_same_time_lose_no_change()
    {
        using var bench = new Bench();
        Task[] work =
        [
            .. Enumerable.Range(100, 50).Select(id => bench.Administrators.AddAsync(
                Bench.Admin, Olena with { Id = new UserId(id) }, CancellationToken.None)),
            .. Enumerable.Range(0, 50).Select(_ => bench.Administrators.RefreshAsync(CancellationToken.None)),
        ];

        await Task.WhenAll(work);

        Assert.Equal(50, bench.Administrators.Current.Visible.Count);
        Assert.Equal(50, bench.AdminCopy.Stored!.Count);
    }

    [Fact]
    public async Task Removal_takes_the_copy_away_before_the_database_is_touched()
    {
        using var bench = new Bench();
        await bench.Administrators.AddAsync(Bench.Admin, Olena, CancellationToken.None);
        bench.AdminStore.IsBroken = true;

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => bench.Administrators.RemoveAsync(Bench.Admin, Olena.Id, Bench.Start, CancellationToken.None));

        // The process could have died here with the removal stored: no copy is left to give the right back.
        Assert.Null(bench.AdminCopy.Stored);
    }

    [Fact]
    public async Task Copy_that_cannot_be_taken_away_means_nobody_is_removed()
    {
        using var bench = new Bench();
        await bench.Administrators.AddAsync(Bench.Admin, Olena, CancellationToken.None);
        bench.AdminCopy.FailsToDiscard = true;

        Removal removal = await bench.Administrators.RemoveAsync(Bench.Admin, Olena.Id, Bench.Start, CancellationToken.None);

        Assert.Equal(RemovalOutcome.Unavailable, removal.Outcome);
        Assert.Single(bench.AdminStore.Rows);
        Assert.True(bench.Administrators.Current.Contains(Olena.Id));
    }

    [Fact]
    public async Task Removal_the_database_did_not_answer_leaves_a_copy_without_the_one_in_doubt()
    {
        using var bench = new Bench();
        await bench.Administrators.AddAsync(Bench.Admin, Olena, CancellationToken.None);
        await bench.Administrators.AddAsync(Bench.Admin, Petro, CancellationToken.None);
        bench.AdminStore.IsDown = true;

        Removal removal = await bench.Administrators.RemoveAsync(Bench.Admin, Olena.Id, Bench.Start, CancellationToken.None);
        bench.AdminStore.IsDown = false;
        await bench.Administrators.RefreshAsync(CancellationToken.None);

        Assert.Equal(RemovalOutcome.Unavailable, removal.Outcome);
        Assert.Equal([Olena, Petro], bench.Administrators.Current.Visible);
        Assert.Equal([Olena, Petro], bench.AdminCopy.Stored);
    }

    [Fact]
    public async Task Copy_between_a_silent_database_and_its_return_does_not_hold_the_one_in_doubt()
    {
        using var bench = new Bench();
        await bench.Administrators.AddAsync(Bench.Admin, Olena, CancellationToken.None);
        await bench.Administrators.AddAsync(Bench.Admin, Petro, CancellationToken.None);
        bench.AdminStore.IsDown = true;

        await bench.Administrators.RemoveAsync(Bench.Admin, Olena.Id, Bench.Start, CancellationToken.None);

        Assert.Equal([Petro], bench.AdminCopy.Stored);
    }

    [Fact]
    public async Task Change_whose_answer_was_lost_is_found_in_the_database_and_reported_as_done()
    {
        using var bench = new Bench();
        bench.AdminStore.LosesAnswer = true;
        AdditionOutcome added = await bench.Administrators.AddAsync(Bench.Admin, Olena, CancellationToken.None);
        bench.AdminStore.LosesAnswer = true;

        Removal removed = await bench.Administrators.RemoveAsync(Bench.Admin, Olena.Id, Bench.Start, CancellationToken.None);

        Assert.Equal(AdditionOutcome.Added, added);
        Assert.Equal(RemovalOutcome.Removed, removed.Outcome);
        Assert.False(bench.Administrators.Current.Contains(Olena.Id));
        Assert.Empty(bench.AdminCopy.Stored!);
    }

    [Fact]
    public async Task Somebody_who_is_no_longer_an_administrator_changes_nothing()
    {
        using var bench = new Bench();
        await bench.Administrators.AddAsync(Bench.Admin, Olena, CancellationToken.None);

        AdditionOutcome added = await bench.Administrators.AddAsync(Petro.Id, Petro with { Id = new UserId(50) }, CancellationToken.None);
        Removal removed = await bench.Administrators.RemoveAsync(Petro.Id, Olena.Id, Bench.Start, CancellationToken.None);

        Assert.Equal((AdditionOutcome.NotAllowed, RemovalOutcome.NotFound), (added, removed.Outcome));
        Assert.Equal([Olena], bench.AdminStore.Rows);
    }

    [Fact]
    public async Task Copy_keeps_the_stored_row_of_a_super_administrator_for_the_day_the_settings_change()
    {
        using var bench = new Bench();
        bench.AdminStore.Rows.AddRange([Olena with { Id = Bench.Owner }, Petro]);

        await bench.Administrators.RefreshAsync(CancellationToken.None);

        Assert.Equal([Petro], bench.Administrators.Current.Visible);
        Assert.Equal(2, bench.AdminCopy.Stored!.Count);
    }
}
