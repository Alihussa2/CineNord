using CineNord.Sse.Data;
using CineNord.Sse.Models;

namespace CineNord.Sse.Services;

// Simulerer kunder, der reserverer, frigiver og køber sæder (som gRPC/WebSockets-klienter ville gøre).
// Skriver et nyt SeatEvent i databasen hvert 3. sekund, så SSE-streamen har noget at sende.
// Slås fra i appsettings.json med "Simulator": { "Enabled": false }
public class SeatSimulator(IServiceScopeFactory scopeFactory, IConfiguration config, ILogger<SeatSimulator> logger)
    : BackgroundService
{
    private static readonly string[] Statuses = ["Held", "Released", "Booked"];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!config.GetValue("Simulator:Enabled", true))
        {
            logger.LogInformation("SeatSimulator er slået fra");
            return;
        }

        // Vent lidt, så databasen er oprettet i Program.cs, før vi skriver
        await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<SseDbContext>();

                var seatEvent = new SeatEvent
                {
                    // Halvdelen af events går til forestilling 7, så demoen er let at følge
                    ScreeningId = Random.Shared.Next(2) == 0 ? 7 : Random.Shared.Next(1, 11),
                    SeatId = Random.Shared.Next(1, 193), // Sal 1 har 12 rækker x 16 sæder
                    Status = Statuses[Random.Shared.Next(Statuses.Length)],
                    ClientId = $"sim-{Random.Shared.Next(1, 6)}",
                    CreatedAt = DateTime.UtcNow
                };

                db.SeatEvents.Add(seatEvent);
                await db.SaveChangesAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "SeatSimulator kunne ikke skrive et event");
            }

            await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
        }
    }
}