using ChatArchiverBot.Infrastructure.Remote;
using ChatArchiverBot.Infrastructure.Tests.Support;

namespace ChatArchiverBot.Infrastructure.Tests.Remote;

public sealed class FolderArchiveTests : IDisposable
{
    private const string Place = "ЖК Соняшник/Документи/2026-12/Договір (5).pdf";
    private readonly Workspace _workspace = new();
    private readonly FolderArchive _archive;

    public FolderArchiveTests()
    {
        _archive = new FolderArchive(_workspace.ArchiveRoot);
    }

    public void Dispose() => _workspace.Dispose();

    [Fact]
    public async Task File_that_is_not_there_has_no_size()
    {
        Assert.Null(await _archive.SizeAsync(Place, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Written_file_lies_in_its_folders_and_has_its_size()
    {
        await WriteAsync([1, 2, 3, 4]);

        Assert.Equal(4, await _archive.SizeAsync(Place, TestContext.Current.CancellationToken));
        Assert.Equal([1, 2, 3, 4], await File.ReadAllBytesAsync(OnDisk(), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Writing_again_replaces_the_file_from_its_first_byte_and_leaves_no_tail()
    {
        await WriteAsync([1, 2, 3, 4, 5, 6]);

        await WriteAsync([9, 8]);

        Assert.Equal([9, 8], await File.ReadAllBytesAsync(OnDisk(), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Empty_file_is_a_file_of_size_zero()
    {
        await WriteAsync([]);

        Assert.Equal(0, await _archive.SizeAsync(Place, TestContext.Current.CancellationToken));
    }

    private async Task WriteAsync(byte[] content)
    {
        using var stream = new MemoryStream(content);
        await _archive.WriteAsync(Place, stream, TestContext.Current.CancellationToken);
    }

    private string OnDisk() => Path.Combine([_workspace.ArchiveRoot, .. Place.Split('/')]);
}
