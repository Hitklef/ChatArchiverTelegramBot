namespace ChatArchiverBot.Domain.Archive;

public sealed record PollSummary(string Question, IReadOnlyList<string> Options);
