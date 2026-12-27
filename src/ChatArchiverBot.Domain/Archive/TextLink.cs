namespace ChatArchiverBot.Domain.Archive;

/// <summary>A hidden link: a span of the text, in UTF-16 units as Telegram counts them, and its address.</summary>
public sealed record TextLink(int Offset, int Length, string Url);
