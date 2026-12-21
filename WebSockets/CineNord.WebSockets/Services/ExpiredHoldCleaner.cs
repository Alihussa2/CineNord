namespace CineNord.WebSockets.Services;

// Frigiver udloebne reservationer hvert 5. sekund, saa alle klienter ser, at saedet er ledigt igen
public class ExpiredHoldCleaner(SeatHoldService holds, ILogger<ExpiredHoldCleaner> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await holds.ReleaseExpiredAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning("Kunne ikke rydde udloebne reservationer: {Message}", ex.Message);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // serveren lukker ned
        }
    }
}
