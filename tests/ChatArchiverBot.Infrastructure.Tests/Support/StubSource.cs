using ChatArchiverBot.Application.Archiving;

namespace ChatArchiverBot.Infrastructure.Tests.Support;

/// <summary>Telegram as the place the files come from: what each file holds, and how it fails when told to.</summary>
internal sealed class StubSource : IAttachmentSource
{
    public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

    /// <summary>Telegram answers that the file will never be given.</summary>
    public string? Refusal { get; set; }

    /// <summary>Telegram does not answer: a failure that may pass.</summary>
    public bool IsDown { get; set; }

    /// <summary>The local disk takes no bytes: the copy fails on our side, not on the side of Telegram.</summary>
    public bool DiskRefuses { get; set; }

    public List<string> Asked { get; } = [];

    public async Task<string?> DownloadAsync(string fileId, Stream destination, CancellationToken cancellationToken)
    {
        Asked.Add(fileId);
        if (IsDown)
        {
            throw new HttpRequestException("no answer");
        }

        if (Refusal is not null)
        {
            return Refusal;
        }

        if (DiskRefuses)
        {
            // More than there is to write: the file under the destination refuses it, as a full disk refuses any write.
            destination.Write(Files[fileId], 0, Files[fileId].Length + 1);
        }

        await destination.WriteAsync(Files[fileId], cancellationToken);
        return null;
    }
}
