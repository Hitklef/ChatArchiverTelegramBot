using Microsoft.Extensions.Hosting;

namespace ChatArchiverBot.Host;

/// <summary>Runs one long-lived task of the service for as long as the service lives.</summary>
internal sealed class BackgroundLoop : BackgroundService
{
    private readonly Func<CancellationToken, Task> _run;

    public BackgroundLoop(Func<CancellationToken, Task> run)
    {
        _run = run;
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) => _run(stoppingToken);
}
