using System.Globalization;
using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Application.Chats;

/// <summary>The words administrators read when the archiving of a chat stops. No text of messages.</summary>
public static class StopNoticeText
{
    public static string For(BotRemovedFromChat stopped, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(stopped);
        return $"🛑 Запис чату зупинено: «{stopped.Title}» ({stopped.ChatId})\n"
            + $"Коли: {Local(stopped.Stop.At, zone)}\n"
            + $"Причина: {Reason(stopped.Stop)}.\n"
            + "Архів збережено. Запис відновиться, коли бота знову додасть адміністратор.";
    }

    public static string Unavailable(ArchivedChat chat, DateTimeOffset at, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(chat);
        return $"⚠️ Чат недоступний: «{chat.Title}» ({chat.ChatId})\n"
            + $"Коли: {Local(at, zone)}\n"
            + "Telegram відповідає, що такого чату немає: можливо, його видалено. "
            + "Запис не зупинено — перевірте чат.";
    }

    /// <summary>The reason in the words of the notice; the log names it by <see cref="StopReason"/>.</summary>
    public static string Reason(ArchivingStop stop)
    {
        ArgumentNullException.ThrowIfNull(stop);
        return stop.Reason switch
        {
            StopReason.RemovedByAdder => $"бота вилучив адміністратор, який його додав, — {Person(stop)}",
            StopReason.RemovedByUser => $"бота вилучив користувач {Person(stop)}",
            StopReason.RemovedByUnknown => "бота вилучено; Telegram не назвав, хто це зробив (анонімний адміністратор)",
            StopReason.ChatDeleted => "чат видалено",
            _ => "бот більше не учасник чату; повідомлення про вилучення не надходило",
        };
    }

    private static string Person(ArchivingStop stop) =>
        string.IsNullOrWhiteSpace(stop.ByName) ? $"id {stop.By}" : $"{stop.ByName} (id {stop.By})";

    private static string Local(DateTimeOffset at, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(at, zone).ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);
}
