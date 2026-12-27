using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Domain.Archive;

/// <summary>Identifies an event for duplicate detection. Built only from fields that are stored in the entry.</summary>
public readonly record struct EntryKey(string Value)
{
    public static EntryKey ForMessage(ChatId chat, MessageId message) => new($"m:{chat}:{message}");

    /// <summary>Two edits within one second differ only by text, so the text hash is part of the key.</summary>
    public static EntryKey ForEdit(ChatId chat, MessageId message, DateTimeOffset editedAt, string? text)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(text ?? string.Empty));
        return new($"e:{chat}:{message}:{Seconds(editedAt)}:{Convert.ToHexStringLower(hash)}");
    }

    public static EntryKey ForBotStatus(ChatId chat, ServiceKind kind, DateTimeOffset at) =>
        new($"s:{chat}:{kind}:{Seconds(at)}");

    /// <summary>Both Telegram messages about one supergroup migration produce this same key.</summary>
    public static EntryKey ForMigration(ChatId oldChat, ChatId newChat) => new($"g:{oldChat}:{newChat}");

    public override string ToString() => Value;

    private static string Seconds(DateTimeOffset instant) =>
        instant.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
}
