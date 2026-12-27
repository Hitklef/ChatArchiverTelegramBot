using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using ChatArchiverBot.Application.Administration;
using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Infrastructure.Files;

/// <summary>The copy of the list of administrators in <c>admins.json</c>, written whole and replaced in one step.</summary>
public sealed class AdministratorsFile : IAdministratorCopy
{
    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Indented = true,
    };

    private readonly StateLayout _layout;

    public AdministratorsFile(StateLayout layout)
    {
        _layout = layout;
    }

    public async Task<IReadOnlyList<Administrator>?> ReadAsync(CancellationToken cancellationToken)
    {
        try
        {
            byte[] content = await File.ReadAllBytesAsync(_layout.AdministratorsFile, cancellationToken);
            using JsonDocument document = JsonDocument.Parse(content);
            return [.. document.RootElement.GetProperty("administrators").EnumerateArray().Select(Read)];
        }
        catch (Exception exception) when (IsMissingOrDamaged(exception))
        {
            return null;
        }
    }

    public Task WriteAsync(IReadOnlyList<Administrator> administrators, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(administrators);
        return AtomicFile.WriteAsync(_layout.AdministratorsFile, Write(administrators), cancellationToken);
    }

    public bool Discard()
    {
        try
        {
            File.Delete(_layout.AdministratorsFile);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool IsMissingOrDamaged(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or JsonException or FormatException
            or InvalidOperationException or KeyNotFoundException or ArgumentException;

    private static Administrator Read(JsonElement administrator) =>
        new(
            new UserId(administrator.Number("id").Required("id")),
            administrator.Text("name").Required("name"),
            new UserId(administrator.Number("added_by").Required("added_by")),
            administrator.Instant("added_at").Required("added_at"));

    private static byte[] Write(IReadOnlyList<Administrator> administrators)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, WriterOptions))
        {
            writer.WriteStartObject();
            writer.WriteNumber("version", 1);
            writer.WriteStartArray("administrators");
            foreach (Administrator administrator in administrators)
            {
                WriteOne(writer, administrator);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return buffer.ToArray();
    }

    private static void WriteOne(Utf8JsonWriter writer, Administrator administrator)
    {
        writer.WriteStartObject();
        writer.WriteNumber("id", administrator.Id.Value);
        writer.WriteString("name", administrator.Name);
        writer.WriteNumber("added_by", administrator.AddedBy.Value);
        writer.WriteString("added_at", administrator.AddedAt.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffffffZ", CultureInfo.InvariantCulture));
        writer.WriteEndObject();
    }
}
