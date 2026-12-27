namespace ChatArchiverBot.Application.Chats;

/// <summary>
/// A bad answer about a chat, waiting to be repeated. It belongs to one registration of the chat:
/// after the bot is removed and added again, an old answer says nothing about the new archive.
/// </summary>
internal readonly record struct Suspicion(ChatPresence Presence, DateTimeOffset AddedAt);
