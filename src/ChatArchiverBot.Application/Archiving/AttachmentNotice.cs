using System.Globalization;

namespace ChatArchiverBot.Application.Archiving;

/// <summary>What administrators read about a file that is not in the archive. Never the name of the file or text of the chat.</summary>
public static class AttachmentNotice
{
    private const double BytesInMegabyte = 1024 * 1024;

    public static string TooLarge(string folder, long messageId, long size, long limit) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"📎 «{folder}»: файл повідомлення №{messageId} не збережено. Його розмір {Megabytes(size)} МБ, а Telegram віддає боту файли до {Megabytes(limit)} МБ.");

    public static string Refused(string folder, long messageId, string reason) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"📎 «{folder}»: файл повідомлення №{messageId} не збережено. Telegram його не віддає ({reason}).");

    private static string Megabytes(long bytes) => (bytes / BytesInMegabyte).ToString("0.#", CultureInfo.InvariantCulture);
}
