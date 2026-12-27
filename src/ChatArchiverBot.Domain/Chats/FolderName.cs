using System.Text;

namespace ChatArchiverBot.Domain.Chats;

/// <summary>
/// Name of an object folder that is safe on Linux and on Windows. Two names that differ only in
/// letter case are the same folder.
/// </summary>
public sealed class FolderName : IEquatable<FolderName>
{
    public const string Fallback = "Без назви";

    private const char Replacement = '_';
    private static readonly char[] Forbidden = ['\\', '/', ':', '*', '?', '"', '<', '>', '|'];
    private static readonly char[] TrimmedEdges = [' ', '.'];

    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        "_index",
    };

    private FolderName(string value)
    {
        Value = value;
    }

    public string Value { get; }

    /// <summary>Builds a safe name from a chat title. Never refuses: an unusable title becomes the fallback.</summary>
    public static FolderName From(string title, int maxBytes)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxBytes, Encoding.UTF8.GetByteCount(Fallback));

        string cleaned = Truncate(Unreserve(Clean(title)), maxBytes).Trim(TrimmedEdges);
        return new FolderName(cleaned.Length == 0 ? Fallback : cleaned);
    }

    /// <summary>Reads a stored name. Returns null when the text is not a name <see cref="From"/> could have produced.</summary>
    public static FolderName? Parse(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        return Unreserve(Clean(value)) == value ? new FolderName(value) : null;
    }

    /// <summary>The same name with a number, used when the plain name is taken.</summary>
    public FolderName WithNumber(int number, int maxBytes)
    {
        string suffix = string.Create(System.Globalization.CultureInfo.InvariantCulture, $" ({number})");
        string stem = Truncate(Value, maxBytes - Encoding.UTF8.GetByteCount(suffix)).TrimEnd(TrimmedEdges);
        return new FolderName(stem + suffix);
    }

    public bool Equals(FolderName? other) =>
        other is not null && string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);

    public override bool Equals(object? obj) => Equals(obj as FolderName);

    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Value);

    public override string ToString() => Value;

    private static string Clean(string title)
    {
        var builder = new StringBuilder(title.Length);
        foreach (char symbol in title)
        {
            builder.Append(IsForbidden(symbol) ? Replacement : symbol);
        }

        return builder.ToString().Trim(TrimmedEdges).Replace("..", "_", StringComparison.Ordinal).Trim(TrimmedEdges);
    }

    private static bool IsForbidden(char symbol) => char.IsControl(symbol) || Array.IndexOf(Forbidden, symbol) >= 0;

    private static string Unreserve(string name)
    {
        // Windows reserves a device name even when an extension follows it.
        string stem = name.Split('.')[0];
        return Reserved.Contains(stem) ? Replacement + name : name;
    }

    private static string Truncate(string name, int maxBytes)
    {
        int bytes = 0;
        int length = 0;
        foreach (Rune rune in name.EnumerateRunes())
        {
            bytes += rune.Utf8SequenceLength;
            if (bytes > maxBytes)
            {
                break;
            }

            length += rune.Utf16SequenceLength;
        }

        return name[..length];
    }
}
