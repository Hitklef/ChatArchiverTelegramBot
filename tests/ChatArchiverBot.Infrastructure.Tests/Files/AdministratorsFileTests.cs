using ChatArchiverBot.Domain.Chats;
using ChatArchiverBot.Infrastructure.Files;
using ChatArchiverBot.Infrastructure.Tests.Support;

namespace ChatArchiverBot.Infrastructure.Tests.Files;

public sealed class AdministratorsFileTests : IDisposable
{
    private static readonly Administrator Olena = new(new UserId(42), "Олена Коваль", new UserId(1), Sample.At(14, 9, 0).AddTicks(1234567));
    private readonly Workspace _workspace = new();

    public void Dispose() => _workspace.Dispose();

    [Fact]
    public async Task Copy_is_read_back_as_it_was_written_and_leaves_no_temporary_file()
    {
        var file = new AdministratorsFile(_workspace.Layout);
        Administrator[] written = [Olena, new Administrator(new UserId(43), "ID 43", new UserId(42), Sample.At(14, 9, 5))];

        await file.WriteAsync(written, CancellationToken.None);

        Assert.Equal(written, await file.ReadAsync(CancellationToken.None));
        Assert.Empty(Directory.EnumerateFiles(_workspace.Root, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Missing_copy_is_no_copy()
    {
        Assert.Null(await new AdministratorsFile(_workspace.Layout).ReadAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{\"administrators\":[{\"id\":42")]
    [InlineData("{\"version\":1}")]
    [InlineData("{\"version\":1,\"administrators\":[{\"id\":42,\"name\":\"Олена\"}]}")]
    public async Task Damaged_copy_is_no_copy(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_workspace.Layout.AdministratorsFile)!);
        await File.WriteAllTextAsync(_workspace.Layout.AdministratorsFile, content, CancellationToken.None);

        Assert.Null(await new AdministratorsFile(_workspace.Layout).ReadAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Discarded_copy_is_gone_and_discarding_nothing_is_no_failure()
    {
        var file = new AdministratorsFile(_workspace.Layout);
        file.Discard();
        await file.WriteAsync([Olena], CancellationToken.None);

        file.Discard();

        Assert.Null(await file.ReadAsync(CancellationToken.None));
    }
}
