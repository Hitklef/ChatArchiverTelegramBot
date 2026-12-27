using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Domain.Tests.Chats;

public class AdministratorsTests
{
    private static readonly UserId Owner = new(1);
    private static readonly UserId Olena = new(42);
    private static readonly UserId Petro = new(43);
    private static readonly DateTimeOffset At = new(2026, 12, 14, 7, 0, 0, TimeSpan.Zero);

    private static Administrator Added(UserId id, string name = "Олена", int minute = 0) => new(id, name, Owner, At.AddMinutes(minute));

    [Fact]
    public void Both_kinds_are_administrators_and_only_the_added_ones_are_shown()
    {
        var administrators = new Administrators([Owner], [Added(Olena)]);

        Assert.True(administrators.Contains(Owner));
        Assert.True(administrators.Contains(Olena));
        Assert.False(administrators.Contains(Petro));
        Assert.Equal([Olena], administrators.Visible.Select(administrator => administrator.Id));
        Assert.Equal([Owner, Olena], administrators.Members.OrderBy(member => member.Value));
    }

    [Fact]
    public void Stored_row_of_a_super_administrator_stays_hidden()
    {
        var administrators = new Administrators([Owner], [Added(Owner, "Власник"), Added(Olena)]);

        Assert.Equal([Olena], administrators.Visible.Select(administrator => administrator.Id));
        Assert.Null(administrators.Find(Owner));
    }

    [Fact]
    public void Somebody_no_longer_in_the_settings_is_an_ordinary_administrator_by_the_stored_row()
    {
        var administrators = new Administrators([Owner], [Added(Petro, "Колишній власник")]);

        Assert.Equal(RemovalOutcome.Removed, administrators.CheckRemoval(Owner, Petro));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(42)]
    [InlineData(0)]
    [InlineData(-7)]
    public void Super_administrator_oneself_and_nobody_cannot_be_added_and_the_answer_is_the_same(long candidate)
    {
        var administrators = new Administrators([Owner], [Added(Olena)]);

        Assert.Equal(AdditionOutcome.NotAllowed, administrators.CheckAddition(Olena, new UserId(candidate)));
    }

    [Fact]
    public void Addition_is_told_apart_from_a_repeat()
    {
        var administrators = new Administrators([Owner], [Added(Olena)]);

        Assert.Equal(AdditionOutcome.Added, administrators.CheckAddition(Owner, Petro));
        Assert.Equal(AdditionOutcome.AlreadyThere, administrators.CheckAddition(Owner, Olena));
    }

    [Fact]
    public void Super_administrator_cannot_be_removed_and_looks_like_nobody()
    {
        var administrators = new Administrators([Owner], [Added(Olena)]);

        Assert.Equal(RemovalOutcome.NotFound, administrators.CheckRemoval(Olena, Owner));
        Assert.Equal(RemovalOutcome.NotFound, administrators.CheckRemoval(Olena, Petro));
    }

    [Fact]
    public void Nobody_removes_oneself_and_anybody_removes_another()
    {
        var administrators = new Administrators([Owner], [Added(Olena), Added(Petro, "Петро", 1)]);

        Assert.Equal(RemovalOutcome.Self, administrators.CheckRemoval(Olena, Olena));
        Assert.Equal(RemovalOutcome.Removed, administrators.CheckRemoval(Olena, Petro));
        Assert.Equal(RemovalOutcome.Removed, administrators.CheckRemoval(Owner, Olena));
    }

    [Fact]
    public void Change_gives_a_new_list_and_leaves_the_old_one_as_it_was()
    {
        var before = new Administrators([Owner], [Added(Olena)]);

        Administrators after = before.With(Added(Petro, "Петро", 1)).Without(Olena);

        Assert.Equal([Olena], before.Visible.Select(administrator => administrator.Id));
        Assert.Equal([Petro], after.Visible.Select(administrator => administrator.Id));
        Assert.True(after.Contains(Owner));
    }

    [Fact]
    public void List_is_in_the_order_people_were_added()
    {
        var administrators = new Administrators([Owner], [Added(Petro, "Петро", 5), Added(Olena, "Олена", 1)]);

        Assert.Equal([Olena, Petro], administrators.Visible.Select(administrator => administrator.Id));
    }
}
