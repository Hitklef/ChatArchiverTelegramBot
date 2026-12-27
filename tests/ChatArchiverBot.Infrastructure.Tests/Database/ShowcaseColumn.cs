namespace ChatArchiverBot.Infrastructure.Tests.Database;

/// <summary>One column of one view of the showcase, as the catalog names it.</summary>
internal sealed record ShowcaseColumn(string View, int Position, string Name, string Type);
