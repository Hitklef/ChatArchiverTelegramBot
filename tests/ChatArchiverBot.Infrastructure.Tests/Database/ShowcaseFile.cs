using System.Text;

namespace ChatArchiverBot.Infrastructure.Tests.Database;

/// <summary>The snapshot file in the repository the tests were built from.</summary>
internal static class ShowcaseFile
{
    private static readonly UTF8Encoding Plain = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Found from the root of the repository, wherever the tests were started.</summary>
    public static string FullPath()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "ChatArchiverBot.slnx")))
        {
            folder = folder.Parent;
        }

        string root = folder?.FullName
            ?? throw new InvalidOperationException("The repository root was not found above the test output.");
        return Path.Combine(root, ShowcaseSnapshot.RelativePath);
    }

    public static Task<string> ReadAsync() => File.ReadAllTextAsync(FullPath(), Plain);

    public static Task WriteAsync(string text) => File.WriteAllTextAsync(FullPath(), text, Plain);

    /// <summary>What to show when the showcase is not what the file says.</summary>
    public static string Difference(string expected, string actual)
    {
        string[] was = expected.Split('\n');
        string[] now = actual.Split('\n');
        int line = Enumerable.Range(0, Math.Min(was.Length, now.Length)).TakeWhile(index => was[index] == now[index]).Count();
        return $"The showcase differs from {ShowcaseSnapshot.RelativePath}, first at line {line + 1}.\n"
            + "Other applications read it: adding is free, changing or removing needs a new version beside the old one.\n"
            + $"If the change is meant, run the tests with {ShowcaseSnapshot.UpdateVariable}=<name of the database for tests> "
            + "and commit the file.\n"
            + $"--- {ShowcaseSnapshot.RelativePath}\n{expected}\n+++ the database\n{actual}";
    }
}
