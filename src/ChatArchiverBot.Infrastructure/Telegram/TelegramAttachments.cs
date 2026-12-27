using ChatArchiverBot.Application.Archiving;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types;

namespace ChatArchiverBot.Infrastructure.Telegram;

/// <summary>The files of messages, as Bot API gives them: first where the file is, then the file.</summary>
public sealed class TelegramAttachments : IAttachmentSource
{
    private const int BadRequest = 400;

    private readonly ITelegramBotClient _client;

    public TelegramAttachments(ITelegramBotClient client)
    {
        _client = client;
    }

    public async Task<string?> DownloadAsync(string fileId, Stream destination, CancellationToken cancellationToken)
    {
        try
        {
            TGFile file = await _client.GetFile(fileId, cancellationToken);
            if (file.FilePath is not { Length: > 0 } path)
            {
                return "telegram gave no path";
            }

            await _client.DownloadFile(path, destination, cancellationToken);
            return null;
        }
        catch (ApiRequestException exception) when (exception.ErrorCode == BadRequest)
        {
            // Telegram's own words about its refusal, such as "file is too big": no text of a chat and no address.
            return $"{BadRequest}: {exception.Message}";
        }
    }
}
