using System.Globalization;
using System.Text.Json;

namespace ChatArchiverBot.Infrastructure.Files;

/// <summary>Reads optional fields of a JSON object without a chain of checks at every call.</summary>
internal static class JsonFields
{
    public static JsonElement? Child(this JsonElement parent, string name) =>
        parent.TryGetProperty(name, out JsonElement child) && child.ValueKind != JsonValueKind.Null ? child : null;

    public static string? Text(this JsonElement parent, string name) => parent.Child(name)?.GetString();

    public static long? Number(this JsonElement parent, string name) => parent.Child(name)?.GetInt64();

    public static DateTimeOffset? Instant(this JsonElement parent, string name) =>
        parent.Text(name) is { } text
            ? DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal)
            : null;

    public static IReadOnlyList<string> Strings(this JsonElement parent, string name) =>
        parent.Child(name) is { } array ? [.. array.EnumerateArray().Select(item => item.GetString() ?? string.Empty)] : [];

    /// <summary>A field the format requires. Its absence means the line is damaged.</summary>
    public static T Required<T>(this T? value, string name)
        where T : struct =>
        value ?? throw new FormatException($"Field '{name}' is missing.");

    public static T Required<T>(this T? value, string name)
        where T : class =>
        value ?? throw new FormatException($"Field '{name}' is missing.");
}
