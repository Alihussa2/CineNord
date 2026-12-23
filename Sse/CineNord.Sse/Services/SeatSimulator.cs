using CineNord.Sse.Data;
using CineNord.Sse.Models;

namespace CineNord.Sse.Services;

// SeatSimulator lader som om, der er kunder, der vælger sæder.
// I et rigtigt system ville events komme fra gRPC/WebSockets, når kunder reserverer.
// Men API'erne skal være uafhængige, så vi laver selv events her til demo og test.
//
// BackgroundService = en opgave, der kører i baggrunden, så længe API'et kører.
// Den startes automatisk af AddHostedService<SeatSimulator>() i Program.cs.
//
// Parametrene får vi via dependency injection:
//   scopeFactory = bruges til at lave en ny DbContext (se forklaring nedenfor)
//   logger       = skriver beskeder i Run-loggen
public class SeatSimulator(IServiceScopeFactory scopeFactory, ILogger<SeatSimulator> logger)
    : BackgroundService
{
    // De tre mulige statusser, vi vælger tilfældigt imellem
    private static readonly string[] Statuses = ["Held", "Released", "Booked"];

    // ExecuteAsync kører én gang, når API'et starter, og kører indtil API'et lukker.
    // stoppingToken bliver "cancelled", når API'et lukkes, så løkken stopper pænt.
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Tabellerne findes allerede her: EnsureCreated() i Program.cs kører,
        // før app.Run() starter baggrundsopgaver som denne.

        // Uendelig løkke: én runde hvert 3. sekund, indtil API'et lukker
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // En BackgroundService lever hele tiden (singleton), men en DbContext må kun
                // leve kort (scoped). Derfor laver vi et nyt "scope" og en ny DbContext hver runde.
                // "using" sørger for, at den bliver lukket igen efter runden.
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<SseDbContext>();

                // Lav et nyt event med tilfældige værdier
                var seatEvent = new SeatEvent
                {
                    // 50 % chance for forestilling 7, ellers en tilfældig mellem 1 og 10.
                    // Så kommer der mange events på forestilling 7, som vi bruger i demoen.
                    ScreeningId = Random.Shared.Next(2) == 0 ? 7 : Random.Shared.Next(1, 11),

                    // Tilfældigt sæde fra 1 til 192 (Next's øvre grænse er ikke med)
                    SeatId = Random.Shared.Next(1, 193),

                    // Tilfældig status: Held, Released eller Booked
                    Status = Statuses[Random.Shared.Next(Statuses.Length)],

                    // Tilfældig "kunde": sim-1 til sim-5
                    ClientId = $"sim-{Random.Shared.Next(1, 6)}"

                    // CreatedAt sættes automatisk til "nu" (standardværdi i SeatEvent)
                };

                // Læg eventet i tabellen og gem. EF Core laver et INSERT, og databasen giver det et nyt Id.
                db.SeatEvents.Add(seatEvent);
                await db.SaveChangesAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                // API'et er ved at lukke - stop løkken
                break;
            }
            catch (Exception ex)
            {
                // Noget gik galt (fx databasen er nede). Vi logger fejlen og prøver igen
                // næste runde, i stedet for at hele simulatoren crasher.
                logger.LogWarning(ex, "SeatSimulator kunne ikke skrive et event");
            }

            // Vent 3 sekunder før næste event
            await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
        }
    }
}
