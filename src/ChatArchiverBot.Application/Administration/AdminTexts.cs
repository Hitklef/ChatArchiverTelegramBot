using System.Globalization;
using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Application.Administration;

/// <summary>What the bot says to administrators in a private chat.</summary>
internal static class AdminTexts
{
    public const string Help =
        "Команди адміністратора:\n"
        + "/admins — список адміністраторів\n"
        + "/addadmin — додати адміністратора: оберіть людину кнопкою\n"
        + "/addadmin <ID> [ім'я] — додати за числовим ID\n"
        + "/deladmin <ID> — вилучити адміністратора";

    public const string ChooseUser = "Натисніть кнопку нижче й оберіть людину, яка стане адміністратором. Запит діє 10 хвилин.";

    public const string ChooseButton = "Обрати користувача";

    public const string ChoiceExpired = "Цей вибір уже не діє. Надішліть /addadmin ще раз.";

    public const string AddUsage = "Вкажіть числовий ID: /addadmin 123456789 Ім'я — або надішліть /addadmin без ID й оберіть людину кнопкою.";

    public const string RemoveUsage = "Вкажіть числовий ID адміністратора: /deladmin 123456789. ID видно в /admins.";

    public const string Welcome =
        "Вас додано до адміністраторів архіву чатів. Тепер ви можете додавати бота в чати й отримуватимете сповіщення.\n\n" + Help;

    private const string Unavailable = "База зараз недоступна, список не змінено. Спробуйте пізніше.";

    public static string Of(AdditionOutcome outcome) => outcome switch
    {
        AdditionOutcome.AlreadyThere => "Ця людина вже адміністратор.",
        AdditionOutcome.Unavailable => Unavailable,
        _ => "Цього користувача додати не можна.",
    };

    public static string Of(RemovalOutcome outcome) => outcome switch
    {
        RemovalOutcome.Self => "Себе вилучити не можна: попросіть іншого адміністратора.",
        RemovalOutcome.Unavailable => Unavailable,
        _ => "Адміністратора з таким ID немає в списку.",
    };

    public const string NotGreeted =
        "Написати цій людині бот не зміг: вона має відкрити бота й натиснути Start, інакше не отримуватиме сповіщень.";

    /// <summary>Telegram takes at most 4096 characters in one message; the list is cut well below that.</summary>
    private const int MessageLimit = 3500;

    public static string Added(Administrator added) => $"Додано: {Line(added)}. Права діють уже зараз.";

    public static string Removed(Administrator removed) =>
        $"Вилучено: {Line(removed)}. Чати, які ця людина додала, записуються далі.";

    public static IReadOnlyList<string> List(IReadOnlyList<Administrator> administrators)
    {
        if (administrators.Count == 0)
        {
            return ["Адміністраторів у списку немає. Додати: /addadmin"];
        }

        var messages = new List<string> { "Адміністратори:" };
        foreach (string line in administrators.Select((administrator, index) => Numbered(index + 1, administrator)))
        {
            if (messages[^1].Length + line.Length >= MessageLimit)
            {
                messages.Add(line);
                continue;
            }

            messages[^1] += "\n" + line;
        }

        return messages;
    }

    public static string AddedNotice(Administrator added, PrivateMessage by) =>
        $"👤 Додано адміністратора: {Line(added)}\nДодав: {by.FromName} (ID {by.From}).";

    public static string RemovedNotice(Administrator removed, PrivateMessage by) =>
        $"👤 Вилучено адміністратора: {Line(removed)}\nВилучив: {by.FromName} (ID {by.From}).";

    private static string Numbered(int number, Administrator administrator) =>
        string.Create(CultureInfo.InvariantCulture, $"{number}. {Line(administrator)}");

    private static string Line(Administrator administrator) => $"{administrator.Name} (ID {administrator.Id})";
}
