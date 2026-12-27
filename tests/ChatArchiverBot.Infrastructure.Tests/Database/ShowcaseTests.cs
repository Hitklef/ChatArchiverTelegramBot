using Npgsql;

namespace ChatArchiverBot.Infrastructure.Tests.Database;

[Collection(TestDatabase.Collection)]
[Trait("Category", TestDatabase.Category)]
public sealed class ShowcaseTests
{
    [Fact]
    public async Task Showcase_is_what_the_snapshot_says()
    {
        await using NpgsqlDataSource database = await TestDatabase.CreateAsync();
        string actual = await ShowcaseCatalog.SnapshotAsync(database);

        if (await UpdateAskedAsync(database))
        {
            await ShowcaseFile.WriteAsync(actual);
            return;
        }

        string expected = await ShowcaseFile.ReadAsync();
        Assert.True(expected == actual, ShowcaseFile.Difference(expected, actual));
    }

    [Fact]
    public async Task Showcase_holds_views_and_functions_only()
    {
        await using NpgsqlDataSource database = await TestDatabase.CreateAsync();

        Assert.Empty(await ShowcaseCatalog.NamesAsync(database, ShowcaseCatalog.NotViews));
        Assert.Empty(await ShowcaseCatalog.NamesAsync(database, ShowcaseCatalog.NotFunctions));
    }

    [Fact]
    public async Task Showcase_reads_with_the_rights_of_the_bot()
    {
        await using NpgsqlDataSource database = await TestDatabase.CreateAsync();

        Assert.Empty(await ShowcaseCatalog.NamesAsync(database, ShowcaseCatalog.InvokerViews));
        Assert.Empty(await ShowcaseCatalog.NamesAsync(database, ShowcaseCatalog.UnsafeFunctions));
    }

    /// <summary>
    /// The file is rewritten only when the variable names the very database the tests run
    /// against: a value left over in a shell or meant for another database changes nothing.
    /// </summary>
    private static async Task<bool> UpdateAskedAsync(NpgsqlDataSource database)
    {
        string? asked = Environment.GetEnvironmentVariable(ShowcaseSnapshot.UpdateVariable);
        if (string.IsNullOrEmpty(asked))
        {
            return false;
        }

        string name = (string)await TestDatabase.ScalarAsync(database, "select current_database()::text");
        return asked == name
            ? true
            : throw new InvalidOperationException(
                $"{ShowcaseSnapshot.UpdateVariable} is '{asked}', and the tests run against database '{name}'. "
                + "Set it to that name to rewrite the snapshot, or clear it to compare.");
    }
}
