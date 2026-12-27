using ChatArchiverBot.Application.Monitoring;

namespace ChatArchiverBot.Infrastructure.Tests.Support;

internal sealed class RecordingNotifier : IAdminNotifier
{
    public List<string> Sent { get; } = [];

    /// <summary>Telegram does not take the message.</summary>
    public bool IsDown { get; set; }

    /// <summary>Telegram answers, but no administrator can be written to.</summary>
    public bool ReachesNobody { get; set; }

    public Task<bool> SendAsync(string text, CancellationToken cancellationToken)
    {
        if (IsDown)
        {
            throw new HttpRequestException("no answer");
        }

        if (ReachesNobody)
        {
            return Task.FromResult(false);
        }

        Sent.Add(text);
        return Task.FromResult(true);
    }
}
