namespace ChatArchiverBot.Domain.Chats;

/// <summary>A person another administrator let in: may add the bot to chats, gets alerts, manages administrators.</summary>
public sealed record Administrator(UserId Id, string Name, UserId AddedBy, DateTimeOffset AddedAt);
