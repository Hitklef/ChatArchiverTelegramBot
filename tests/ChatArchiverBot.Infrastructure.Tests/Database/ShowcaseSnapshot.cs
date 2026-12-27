using System.Globalization;
using System.Text;

namespace ChatArchiverBot.Infrastructure.Tests.Database;

/// <summary>
/// The text of <c>db/showcase.snapshot</c>: everything in schema <c>archive_api</c> that other
/// applications may read. A change of that file in a pull request is what tells them.
/// </summary>
internal static class ShowcaseSnapshot
{
    /// <summary>Where the file lies, from the root of the repository.</summary>
    public const string RelativePath = "db/showcase.snapshot";

    /// <summary>Set to the name of the database for tests to write the file instead of comparing.</summary>
    public const string UpdateVariable = "CHATARCHIVER_UPDATE_SHOWCASE";

    private const string Header =
        "# The showcase of chat-archiver: every view and function in schema archive_api,\n"
        + "# the only things other applications read. Written by the test of category Database;\n"
        + "# never edited by hand. To update it on purpose, run those tests with\n"
        + "# CHATARCHIVER_UPDATE_SHOWCASE=<name of the database for tests>.\n"
        + "#\n"
        + "# Adding a view, a function, or a column at the end of a view is free.\n"
        + "# Changing or removing one is done as a new version beside the old one (v_messages_v2),\n"
        + "# and the pull request says until which date the old one lives.\n";

    public static string Compose(
        IEnumerable<ShowcaseColumn> columns,
        IEnumerable<ShowcaseView> views,
        IEnumerable<string> functions)
    {
        var text = new StringBuilder(Header);
        Section(text, "view columns", columns.Select(Line));
        Section(text, "view definitions", views.Select(view => $"-- {view.Name}\n{view.Definition.Trim()}\n"));
        Section(text, "functions", functions.Select(function => function.Trim() + "\n"));
        return text.Replace("\r\n", "\n").Replace('\r', '\n').ToString();
    }

    private static string Line(ShowcaseColumn column) =>
        string.Create(CultureInfo.InvariantCulture, $"{column.View}\t{column.Position}\t{column.Name}\t{column.Type}");

    private static void Section(StringBuilder text, string title, IEnumerable<string> entries)
    {
        text.Append("\n== ").Append(title).Append(" ==\n");
        foreach (string entry in entries)
        {
            text.Append(entry).Append('\n');
        }
    }
}
