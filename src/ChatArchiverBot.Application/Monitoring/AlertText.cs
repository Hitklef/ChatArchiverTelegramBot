using System.Globalization;
using ChatArchiverBot.Domain.Monitoring;

namespace ChatArchiverBot.Application.Monitoring;

/// <summary>The words administrators read. Never contains text from object chats.</summary>
public static class AlertText
{
    public static string For(DueNotice notice, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(notice);
        IncidentState incident = notice.Incident;
        string title = Title(incident.Key.Kind);
        string since = TimeZoneInfo.ConvertTime(incident.FirstSeenAt, zone).ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);
        return notice.Kind switch
        {
            NoticeKind.Opened => $"⚠️ {title}\n{incident.LastReason}\nПочаток: {since}. Повторів: {incident.Occurrences}.",
            NoticeKind.Reminder => $"⏰ Досі триває: {title}\n{incident.LastReason}\nПочаток: {since}. Повторів: {incident.Occurrences}.",
            _ => $"✅ Минуло: {title}\nТривало: {Duration(incident)}. Повторів: {incident.Occurrences}.{Aftermath(incident.Key.Kind)}",
        };
    }

    private static string Title(IncidentKind kind) => kind switch
    {
        IncidentKind.TokenConflict => "Токеном бота користується ще один процес",
        IncidentKind.DiskWriteFailed => "Запис на диск не вдається",
        IncidentKind.RegistryCorrupted => "Реєстр чатів зіпсований, бот не приймає повідомлень",
        IncidentKind.RegistryUnavailable => "Файл реєстру чатів зник, а копію в базі не вдається прочитати: бот чекає і не приймає повідомлень",
        IncidentKind.UnregisteredChat => "Повідомлення з групи, якої немає в реєстрі",
        IncidentKind.TelegramUnreachable => "Telegram не відповідав",
        IncidentKind.DatabaseUnavailable => "База недоступна або копія в базі не оновлюється",
        IncidentKind.ArchiveLagging => "Передача в архів відстає: повідомлення чекають у черзі",
        IncidentKind.AttachmentsLagging => "Передача вкладень в архів відстає: файли чекають у черзі",
        _ => "Внутрішній обробник подій падає",
    };

    private static string Aftermath(IncidentKind kind) => kind switch
    {
        IncidentKind.DatabaseUnavailable => "\nКопія в базі наздоганяє з черги, нічого не втрачено.",
        IncidentKind.TelegramUnreachable or IncidentKind.DiskWriteFailed or IncidentKind.TokenConflict =>
            "\nПовідомлення за цей час Telegram доставляє зараз; втрачено лише те, що чекало довше доби.",
        IncidentKind.ArchiveLagging => "\nЧергу передано в архів, нічого не втрачено.",
        IncidentKind.AttachmentsLagging => "\nЧергу файлів розібрано. Чи кожен файл збережено, записано в attachments/<місяць>.jsonl у папці чату.",
        _ => string.Empty,
    };

    private static string Duration(IncidentState incident)
    {
        TimeSpan lasted = (incident.ResolvedAt ?? incident.FirstSeenAt) - incident.FirstSeenAt;
        return lasted.TotalHours >= 1
            ? string.Create(CultureInfo.InvariantCulture, $"{(int)lasted.TotalHours} год {lasted.Minutes} хв")
            : string.Create(CultureInfo.InvariantCulture, $"{lasted.Minutes} хв {lasted.Seconds} с");
    }
}
