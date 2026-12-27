namespace ChatArchiverBot.Application.Monitoring;

public interface IAdminNotifier
{
    /// <summary>Returns true when at least one administrator received the message.</summary>
    Task<bool> SendAsync(string text, CancellationToken cancellationToken);
}
