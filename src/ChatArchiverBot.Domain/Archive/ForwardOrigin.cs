namespace ChatArchiverBot.Domain.Archive;

/// <summary>Where a forwarded message came from: a person, a chat or a channel, by display name.</summary>
public sealed record ForwardOrigin(string Name);
