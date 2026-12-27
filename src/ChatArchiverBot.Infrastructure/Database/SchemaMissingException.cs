namespace ChatArchiverBot.Infrastructure.Database;

/// <summary>
/// A schema of the bot is not in the database. The bot does not create its schemas: whoever
/// manages the database does, and the role of the bot needs no right to.
/// </summary>
public sealed class SchemaMissingException : Exception
{
    public SchemaMissingException()
    {
    }

    public SchemaMissingException(string message)
        : base(message)
    {
    }

    public SchemaMissingException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>The message for the person who runs the migration: what is missing and how to fix it.</summary>
    public static SchemaMissingException For(IReadOnlyCollection<string> missing) =>
        new($"Schema {string.Join(", ", missing)} does not exist in this database. "
            + "The bot does not create schemas: create them with the role of the bot as their owner, then run --migrate again.");
}
