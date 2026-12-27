using System.Globalization;

namespace ChatArchiverBot.Domain.Chats;

/// <summary>Telegram chat number. It changes when a group becomes a supergroup.</summary>
public readonly record struct ChatId(long Value)
{
    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
