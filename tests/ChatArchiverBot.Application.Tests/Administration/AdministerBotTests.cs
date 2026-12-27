using ChatArchiverBot.Application.Tests.Fakes;
using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Application.Tests.Administration;

public class AdministerBotTests
{
    private static readonly UserId Olena = new(42);
    private static readonly UserId Petro = new(43);
    private static readonly ChatId Office = new(-20);

    [Fact]
    public async Task Stranger_gets_no_answer_and_changes_nothing()
    {
        using var bench = new Bench();

        await bench.SayAsync(Bench.Stranger, "/addadmin 99 Я");
        await bench.SayAsync(Bench.Stranger, "/admins");

        Assert.Empty(bench.PrivateChat.Sent);
        Assert.Empty(bench.PrivateChat.Asked);
        Assert.Empty(bench.AdminStore.Rows);
    }

    [Fact]
    public async Task Added_administrator_has_the_rights_at_once()
    {
        using var bench = new Bench();
        await bench.Starter.ExecuteAsync(CancellationToken.None);

        await bench.SayAsync(Bench.Admin, "/addadmin 42 Олена Коваль");
        await bench.RecordAsync(Bench.Added(Office, "Офіс", Olena));

        Assert.Equal("Олена Коваль", Assert.Single(bench.AdminStore.Rows).Name);
        Assert.Equal(["added 42 by 1"], bench.AdminStore.Changes);
        Assert.Single(bench.RegistryStore.Saved);
        Assert.Empty(bench.Gateway.Left);
        Assert.Equal("Додано: Олена Коваль (ID 42). Права діють уже зараз.", bench.PrivateChat.To(Bench.Admin).Last());
        Assert.Equal(bench.AdminStore.Rows, bench.AdminCopy.Stored);
    }

    [Fact]
    public async Task New_administrator_is_greeted_and_may_use_the_commands()
    {
        using var bench = new Bench();
        await bench.SayAsync(Bench.Admin, "/addadmin 42 Олена");

        await bench.SayAsync(Olena, "/addadmin 43 Петро");

        Assert.Contains("Вас додано до адміністраторів", bench.PrivateChat.To(Olena).First(), StringComparison.Ordinal);
        Assert.Equal([Olena, Petro], bench.Administrators.Current.Visible.Select(administrator => administrator.Id));
    }

    [Fact]
    public async Task Person_who_never_started_the_bot_is_added_and_the_adder_is_told_what_to_do()
    {
        using var bench = new Bench();
        bench.PrivateChat.Unreachable.Add(Olena);

        await bench.SayAsync(Bench.Admin, "/addadmin 42");

        Assert.True(bench.Administrators.Current.Contains(Olena));
        Assert.Contains("натиснути Start", bench.PrivateChat.To(Bench.Admin).Last(), StringComparison.Ordinal);
        Assert.Equal("ID 42", bench.AdminStore.Rows[0].Name);
    }

    [Fact]
    public async Task Button_choice_adds_the_chosen_person_once_and_only_as_the_answer_to_the_request()
    {
        using var bench = new Bench();
        await bench.SayAsync(Bench.Admin, "/addadmin");
        int request = Assert.Single(bench.PrivateChat.Asked).RequestId;

        await bench.ChooseAsync(Bench.Admin, request, Olena);
        await bench.ChooseAsync(Bench.Admin, request, Petro);

        Assert.Equal("Олена Коваль", Assert.Single(bench.AdminStore.Rows).Name);
        Assert.Contains("уже не діє", bench.PrivateChat.To(Bench.Admin).Last(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Choice_nobody_asked_for_an_old_one_or_somebody_elses_is_refused()
    {
        using var bench = new Bench();
        await bench.ChooseAsync(Bench.Admin, 1, Olena);
        await bench.SayAsync(Bench.Admin, "/addadmin");
        int request = bench.PrivateChat.Asked[0].RequestId;

        await bench.ChooseAsync(Bench.Owner, request, Olena);
        await bench.ChooseAsync(Bench.Admin, request + 5, Olena);
        await bench.SayAsync(Bench.Admin, "/addadmin");
        bench.Clock.Advance(TimeSpan.FromMinutes(11));
        await bench.ChooseAsync(Bench.Admin, bench.PrivateChat.Asked[1].RequestId, Olena);

        Assert.Empty(bench.AdminStore.Rows);
    }

    [Theory]
    [InlineData("/addadmin 1")]
    [InlineData("/addadmin 2")]
    [InlineData("/addadmin 42")]
    [InlineData("/addadmin 0")]
    public async Task Super_administrator_and_oneself_cannot_be_added_and_the_answer_does_not_tell_them_apart(string command)
    {
        using var bench = new Bench();
        await bench.SayAsync(Bench.Admin, "/addadmin 42 Олена");

        await bench.SayAsync(Olena, command);

        Assert.Equal("Цього користувача додати не можна.", bench.PrivateChat.To(Olena).Last());
        Assert.Single(bench.AdminStore.Rows);
    }

    [Fact]
    public async Task Adding_the_same_person_again_changes_nothing()
    {
        using var bench = new Bench();
        await bench.SayAsync(Bench.Admin, "/addadmin 42 Олена");

        await bench.SayAsync(Bench.Admin, "/addadmin 42 Олена");

        Assert.Single(bench.AdminStore.Rows);
        Assert.Single(bench.AdminStore.Changes);
        Assert.Equal("Ця людина вже адміністратор.", bench.PrivateChat.To(Bench.Admin).Last());
    }

    [Fact]
    public async Task List_shows_the_added_administrators_and_never_a_super_administrator()
    {
        using var bench = new Bench();
        await bench.SayAsync(Bench.Admin, "/admins");
        await bench.SayAsync(Bench.Admin, "/addadmin 42 Олена");
        await bench.SayAsync(Bench.Admin, "/addadmin 43 Петро");

        await bench.SayAsync(Olena, "/admins");

        Assert.Contains("немає", bench.PrivateChat.To(Bench.Admin).First(), StringComparison.Ordinal);
        Assert.Equal("Адміністратори:\n1. Олена (ID 42)\n2. Петро (ID 43)", bench.PrivateChat.To(Olena).Last());
    }

    [Fact]
    public async Task Long_list_comes_in_several_messages_each_within_the_limit_of_telegram()
    {
        using var bench = new Bench();
        bench.AdminStore.Rows.AddRange(Enumerable.Range(100, 150).Select(
            id => new Administrator(new UserId(id), new string('я', 64), Bench.Admin, Bench.Start.AddSeconds(id))));
        await bench.Administrators.RefreshAsync(CancellationToken.None);

        await bench.SayAsync(Bench.Admin, "/admins");

        string[] parts = [.. bench.PrivateChat.To(Bench.Admin)];
        Assert.True(parts.Length > 1);
        Assert.All(parts, part => Assert.InRange(part.Length, 1, 4096));
        Assert.Equal(150, parts.Sum(part => part.Split('\n').Count(line => line.Contains("(ID ", StringComparison.Ordinal))));
    }

    [Fact]
    public async Task Choice_from_an_older_button_leaves_the_newer_request_waiting()
    {
        using var bench = new Bench();
        await bench.SayAsync(Bench.Admin, "/addadmin");
        await bench.SayAsync(Bench.Admin, "/addadmin");

        await bench.ChooseAsync(Bench.Admin, bench.PrivateChat.Asked[0].RequestId, Petro);
        await bench.ChooseAsync(Bench.Admin, bench.PrivateChat.Asked[1].RequestId, Olena);

        Assert.Equal(Olena, Assert.Single(bench.AdminStore.Rows).Id);
    }

    [Fact]
    public async Task Numbers_of_requests_are_not_a_counter_an_old_button_could_guess()
    {
        using var first = new Bench();
        using var afterRestart = new Bench();
        await first.SayAsync(Bench.Admin, "/addadmin");
        await afterRestart.SayAsync(Bench.Admin, "/addadmin");

        await afterRestart.ChooseAsync(Bench.Admin, first.PrivateChat.Asked[0].RequestId, Olena);

        Assert.Empty(afterRestart.AdminStore.Rows);
    }

    [Fact]
    public async Task Person_stored_past_the_bot_is_not_added_twice_and_the_list_catches_up()
    {
        using var bench = new Bench();
        await bench.Administrators.RefreshAsync(CancellationToken.None);
        bench.AdminStore.Rows.Add(new Administrator(Olena, "Олена з бази", Bench.Owner, Bench.Start));

        await bench.SayAsync(Bench.Admin, "/addadmin 42 Інше ім'я");

        Assert.Equal("Ця людина вже адміністратор.", bench.PrivateChat.To(Bench.Admin).Last());
        Assert.Empty(bench.AdminStore.Changes);
        Assert.Equal("Олена з бази", Assert.Single(bench.Administrators.Current.Visible).Name);
    }

    [Fact]
    public async Task Removed_administrator_loses_the_rights_at_once_and_the_chats_stay()
    {
        using var bench = new Bench();
        await bench.Starter.ExecuteAsync(CancellationToken.None);
        await bench.SayAsync(Bench.Admin, "/addadmin 42 Олена");
        await bench.RecordAsync(Bench.Added(Office, "Офіс", Olena));

        await bench.SayAsync(Bench.Admin, "/deladmin 42");
        await bench.RecordAsync(Bench.Added(new ChatId(-21), "Склад", Olena), Bench.Text(Office, 1, Bench.Start));
        await bench.SayAsync(Olena, "/admins");

        Assert.Empty(bench.AdminStore.Rows);
        Assert.Equal(["added 42 by 1", "removed 42 by 1"], bench.AdminStore.Changes);
        Assert.Equal([new ChatId(-21)], bench.Gateway.Left);
        Assert.Contains(bench.Outbox.All, entry => entry.MessageId is not null);
        Assert.DoesNotContain(bench.PrivateChat.To(Olena), text => text.StartsWith("Адміністратор", StringComparison.Ordinal));
        Assert.Empty(bench.AdminCopy.Stored!);
    }

    [Theory]
    [InlineData("/deladmin 1")]
    [InlineData("/deladmin 2")]
    [InlineData("/deladmin 777")]
    public async Task Super_administrator_cannot_be_removed_and_looks_like_nobody(string command)
    {
        using var bench = new Bench();
        await bench.SayAsync(Bench.Admin, "/addadmin 42 Олена");

        await bench.SayAsync(Olena, command);

        Assert.Equal("Адміністратора з таким ID немає в списку.", bench.PrivateChat.To(Olena).Last());
        Assert.True(bench.Administrators.Current.Contains(Bench.Admin));
        Assert.Single(bench.AdminStore.Changes);
    }

    [Fact]
    public async Task Nobody_removes_oneself()
    {
        using var bench = new Bench();
        await bench.SayAsync(Bench.Admin, "/addadmin 42 Олена");

        await bench.SayAsync(Olena, "/deladmin 42");

        Assert.Contains("Себе вилучити не можна", bench.PrivateChat.To(Olena).Last(), StringComparison.Ordinal);
        Assert.Single(bench.AdminStore.Rows);
    }

    [Fact]
    public async Task Change_is_told_to_the_super_administrators_only_and_not_to_the_one_who_made_it()
    {
        using var bench = new Bench();
        await bench.SayAsync(Bench.Admin, "/addadmin 42 Олена");
        await bench.SayAsync(Bench.Admin, "/addadmin 43 Петро");

        await bench.SayAsync(Olena, "/deladmin 43");

        Assert.Contains("👤 Вилучено адміністратора: Петро (ID 43)\nВилучив: Людина 42 (ID 42).", bench.PrivateChat.To(Bench.Owner));
        Assert.Contains(bench.PrivateChat.To(Bench.Admin), text => text.StartsWith("👤 Вилучено", StringComparison.Ordinal));
        Assert.DoesNotContain(bench.PrivateChat.To(Bench.Owner), text => text.StartsWith("Додано:", StringComparison.Ordinal));
        Assert.DoesNotContain(bench.PrivateChat.To(Olena), text => text.StartsWith("👤", StringComparison.Ordinal));
        Assert.DoesNotContain(bench.PrivateChat.To(Bench.Admin), text => text.StartsWith("👤 Додано", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Database_that_does_not_answer_changes_nothing_and_says_so()
    {
        using var bench = new Bench();
        await bench.SayAsync(Bench.Admin, "/addadmin 42 Олена");
        bench.AdminStore.IsDown = true;

        await bench.SayAsync(Bench.Admin, "/addadmin 43 Петро");
        await bench.SayAsync(Bench.Admin, "/deladmin 42");

        Assert.Equal([Olena], bench.Administrators.Current.Visible.Select(administrator => administrator.Id));
        Assert.All(bench.PrivateChat.To(Bench.Admin).TakeLast(2), text => Assert.Contains("База зараз недоступна", text, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("/start")]
    [InlineData("/help")]
    [InlineData("привіт")]
    [InlineData("")]
    public async Task Anything_else_from_an_administrator_is_answered_with_the_commands(string text)
    {
        using var bench = new Bench();

        await bench.SayAsync(Bench.Admin, text);

        Assert.StartsWith("Команди адміністратора:", Assert.Single(bench.PrivateChat.Sent).Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/addadmin abc", "/addadmin 123456789")]
    [InlineData("/addadmin -5", "/addadmin 123456789")]
    [InlineData("/deladmin", "/deladmin 123456789")]
    [InlineData("/deladmin Олена", "/deladmin 123456789")]
    public async Task Command_without_a_number_is_answered_with_how_to_write_it(string command, string hint)
    {
        using var bench = new Bench();

        await bench.SayAsync(Bench.Admin, command);

        Assert.Contains(hint, Assert.Single(bench.PrivateChat.Sent).Text, StringComparison.Ordinal);
        Assert.Empty(bench.AdminStore.Rows);
    }

    [Fact]
    public async Task Command_with_the_name_of_the_bot_and_a_long_name_in_several_lines_is_understood()
    {
        using var bench = new Bench();

        await bench.SayAsync(Bench.Admin, "/AddAdmin@archive_bot 42 Олена\nКоваль " + new string('я', 100));

        Administrator added = Assert.Single(bench.AdminStore.Rows);
        Assert.Equal(64, added.Name.Length);
        Assert.StartsWith("Олена Коваль ", added.Name, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Command_that_breaks_never_breaks_the_caller()
    {
        using var bench = new Bench();
        bench.AdminStore.IsBroken = true;

        await bench.SayAsync(Bench.Admin, "/addadmin 42 Олена");

        Assert.Empty(bench.AdminStore.Rows);
    }
}
