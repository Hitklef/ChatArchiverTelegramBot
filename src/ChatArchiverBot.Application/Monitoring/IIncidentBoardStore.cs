using ChatArchiverBot.Domain.Monitoring;

namespace ChatArchiverBot.Application.Monitoring;

public interface IIncidentBoardStore
{
    /// <summary>Returns an empty board when nothing usable is stored: open incidents are then detected anew.</summary>
    Task<IncidentBoard> LoadAsync(CancellationToken cancellationToken);

    Task SaveAsync(IncidentBoard board, CancellationToken cancellationToken);
}
