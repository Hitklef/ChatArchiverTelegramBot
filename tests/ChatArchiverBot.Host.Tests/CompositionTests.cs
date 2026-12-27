using ChatArchiverBot.Infrastructure.Database;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ChatArchiverBot.Host.Tests;

public class CompositionTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "chatarchiver-tests", "composition");

    [Theory]
    [InlineData("Archiver:BotToken", "Archiver__BotToken")]
    [InlineData("Archiver:Administrators:0", "Archiver__Administrators")]
    [InlineData("Archiver:Storage:Folder", "Archiver__Storage__Folder")]
    [InlineData("Archiver:StateRoot", "Archiver__StateRoot")]
    [InlineData("Archiver:Database", "Archiver__Database")]
    public void Missing_setting_is_named_and_the_service_does_not_start(string removed, string named)
    {
        Dictionary<string, string?> settings = Service.Settings(Root);
        settings.Remove(removed);
        using ServiceProvider provider = Service.Build(settings, services => services.AddLogging());

        var failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<ArchiverOptions>>().Value);

        Assert.Contains(named, failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Wrong_setting_is_named_without_its_value()
    {
        Dictionary<string, string?> settings = Service.Settings(Root);
        settings["Archiver:TimeZone"] = "Mars/Olympus";
        using ServiceProvider provider = Service.Build(settings, services => services.AddLogging());

        var failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<ArchiverOptions>>().Value);

        Assert.Contains("Archiver__TimeZone", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Olympus", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Archiver__Storage__User")]
    [InlineData("Archiver__Storage__HostKeyFingerprint")]
    [InlineData("Archiver__Storage__Password or Archiver__Storage__PrivateKeyFile")]
    [InlineData("Archiver__Storage__Root")]
    public void Archive_on_a_host_needs_a_user_a_checked_host_key_a_way_to_sign_in_and_a_folder(string named)
    {
        Dictionary<string, string?> settings = Service.Settings(Root);
        settings.Remove("Archiver:Storage:Folder");
        settings["Archiver:Storage:Host"] = "storage.example";
        using ServiceProvider provider = Service.Build(settings, services => services.AddLogging());

        var failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<ArchiverOptions>>().Value);

        Assert.Contains(named, failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("storage.example", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Archive_cannot_be_both_a_folder_and_a_host()
    {
        Dictionary<string, string?> settings = Service.Settings(Root);
        settings["Archiver:Storage:Host"] = "storage.example";
        using ServiceProvider provider = Service.Build(settings, services => services.AddLogging());

        var failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<ArchiverOptions>>().Value);

        Assert.Contains("Exactly one of Archiver__Storage__Folder and Archiver__Storage__Host", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Archive_on_a_host_with_everything_named_is_accepted_without_connecting()
    {
        Dictionary<string, string?> settings = Service.Settings(Root);
        settings.Remove("Archiver:Storage:Folder");
        settings["Archiver:Storage:Host"] = "storage.example";
        settings["Archiver:Storage:User"] = "collector";
        settings["Archiver:Storage:Password"] = "not-a-real-one";
        settings["Archiver:Storage:HostKeyFingerprint"] = "SHA256:AAAA";
        settings["Archiver:Storage:Root"] = "/archive";
        using ServiceProvider provider = Service.Build(settings, services => services.AddLogging());

        Assert.NotNull(provider.GetRequiredService<IOptions<ArchiverOptions>>().Value);
        Assert.IsType<ChatArchiverBot.Infrastructure.Remote.SftpArchive>(provider.GetRequiredService<ChatArchiverBot.Application.Archiving.IRemoteArchive>());
    }

    [Fact]
    public void Container_creates_every_service_of_the_process()
    {
        using ServiceProvider provider = Service.Build(Service.Settings(Root), services => services.AddLogging());

        Assert.Equal(6, provider.GetServices<IHostedService>().Count());
        Assert.NotNull(provider.GetRequiredService<ChatArchiverBot.Infrastructure.Outbox.AttachmentDelivery>());
        Assert.NotNull(provider.GetRequiredService<ArchiverLoops>());
        Assert.NotNull(provider.GetRequiredService<DatabaseCopier>());
        Assert.NotNull(provider.GetRequiredService<ChatArchiverBot.Infrastructure.Outbox.ArchiveDelivery>());
        Assert.NotNull(provider.GetRequiredService<OpsLogPump>());
        Assert.NotNull(provider.GetRequiredService<Migrator>());
        Assert.Contains(provider.GetServices<ILoggerProvider>(), logs => logs is DatabaseLoggerProvider);
    }

    [Fact]
    public void Repository_holds_no_settings_files()
    {
        string root = RepositoryRoot();
        string[] forbidden = ["appsettings*.json", ".env", ".env.*", "compose*.yaml", "compose*.yml", "docker-compose*.y*ml"];

        IEnumerable<string> found = forbidden
            .SelectMany(pattern => Directory.EnumerateFiles(root, pattern, SearchOption.AllDirectories))
            .Select(path => Path.GetRelativePath(root, path))
            .Where(path => !IsLocalOnly(path));

        Assert.Empty(found);
    }

    /// <summary>Folders the tracked <c>.gitignore</c> keeps out of the repository, and build output.</summary>
    private static bool IsLocalOnly(string relativePath)
    {
        string[] localOnly = ["plan", "plans", "todo", "deploy", "tmp-handover", "bin", "obj", ".git", ".vs"];
        return relativePath.Split(Path.DirectorySeparatorChar).Any(part => localOnly.Contains(part, StringComparer.OrdinalIgnoreCase));
    }

    private static string RepositoryRoot()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "ChatArchiverBot.slnx")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException("The repository root was not found above the test output.");
    }
}
