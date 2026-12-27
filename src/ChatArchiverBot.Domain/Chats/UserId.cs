using System.Globalization;

namespace ChatArchiverBot.Domain.Chats;

/// <summary>Telegram user number.</summary>
public readonly record struct UserId(long Value)
{
    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
