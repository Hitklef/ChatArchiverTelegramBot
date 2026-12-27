using System.Globalization;

namespace ChatArchiverBot.Domain.Archive;

/// <summary>Number of a message inside its chat.</summary>
public readonly record struct MessageId(long Value)
{
    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
