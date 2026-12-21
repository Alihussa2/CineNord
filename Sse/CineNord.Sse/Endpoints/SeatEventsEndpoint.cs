using System.Text.Json;
using CineNord.Sse.Data;
using Microsoft.EntityFrameworkCore;

namespace CineNord.Sse.Endpoints;

public static class SeatEventsEndpoint
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static void MapSeatEvents(this IEndpointRouteBuilder app)
    {
        // GET /v1/screenings/7/seat-events
        // Valgfrit: header "Last-Event-ID: 25" (eller ?lastEventId=25) = send kun events efter id 25
        // Valgfrit: ?maxEvents=3 = luk streamen efter 3 sæde-events (bruges af Postman-testene)
        app.MapGet("/v1/screenings/{id:int}/seat-events", StreamSeatEvents);
    }

    private static async Task<IResult> StreamSeatEvents(
        int id,
        string? lastEventId,
        int? maxEvents,
        HttpContext ctx,
        SseDbContext db,
        CancellationToken ct)
    {
        // 1. Gyldig maxEvents? (1-1000)
        if (maxEvents is not null && (maxEvents < 1 || maxEvents > 1000))
            return Results.BadRequest(new { error = "maxEvents skal være mellem 1 og 1000" });

        // 2. Findes forestillingen? Ellers 404 (før streamen starter)
        var screening = await db.Screenings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct);
        if (screening is null)
            return Results.NotFound(new { error = $"Forestilling med id {id} findes ikke" });

        // 3. Hvor skal vi starte? Header bruges af browseren ved genforbindelse, query af Postman
        var resumeFrom = ctx.Request.Headers["Last-Event-ID"].FirstOrDefault() ?? lastEventId;
        long lastId;
        if (resumeFrom is null)
        {
            // Ingen Last-Event-ID: send kun nye events fra nu af
            lastId = await db.SeatEvents.Where(e => e.ScreeningId == id)
                .MaxAsync(e => (long?)e.Id, ct) ?? 0;
        }
        else if (!long.TryParse(resumeFrom, out lastId) || lastId < 0)
        {
            return Results.BadRequest(new { error = "Last-Event-ID skal være et tal på 0 eller mere" });
        }

        // 4. SSE-headers
        ctx.Response.Headers.ContentType = "text/event-stream";
        ctx.Response.Headers.CacheControl = "no-cache";
        ctx.Response.Headers["X-Accel-Buffering"] = "no";

        // Første besked: fortæl klienten hvilken forestilling den følger, og at den skal prøve igen efter 3 sek.
        var hello = JsonSerializer.Serialize(new
        {
            screening.Id,
            screening.MovieTitle,
            screening.AuditoriumName,
            screening.StartsAt
        }, Json);
        await ctx.Response.WriteAsync($"retry: 3000\nevent: connected\ndata: {hello}\n\n", ct);
        await ctx.Response.Body.FlushAsync(ct);

        var lastPing = DateTime.UtcNow;
        var sent = 0;

        try
        {
            while (!ct.IsCancellationRequested)
            {
                // 5. Hent nye events for forestillingen (EF Core = parametriseret SQL, ingen injection)
                var events = await db.SeatEvents
                    .AsNoTracking()
                    .Where(e => e.ScreeningId == id && e.Id > lastId)
                    .OrderBy(e => e.Id)
                    .Take(100)
                    .ToListAsync(ct);

                foreach (var e in events)
                {
                    var data = JsonSerializer.Serialize(new
                    {
                        e.ScreeningId,
                        e.SeatId,
                        e.Status,
                        e.ClientId,
                        e.CreatedAt
                    }, Json);

                    // fx "event: seat_held"
                    await ctx.Response.WriteAsync(
                        $"id: {e.Id}\nevent: seat_{e.Status.ToLowerInvariant()}\ndata: {data}\n\n", ct);
                    lastId = e.Id;
                    sent++;

                    // 6. maxEvents nået: afslut streamen pænt, så klienten (fx Postman) får et færdigt svar
                    if (maxEvents is not null && sent >= maxEvents)
                    {
                        await ctx.Response.WriteAsync("event: done\ndata: {}\n\n", ct);
                        await ctx.Response.Body.FlushAsync(ct);
                        return Results.Empty;
                    }
                }

                // 7. Kommentar-linje hvert 15. sek., så forbindelsen ikke lukkes af proxyer
                if (DateTime.UtcNow - lastPing > TimeSpan.FromSeconds(15))
                {
                    await ctx.Response.WriteAsync(": ping\n\n", ct);
                    lastPing = DateTime.UtcNow;
                }

                await ctx.Response.Body.FlushAsync(ct);
                await Task.Delay(1000, ct);
            }
        }
        catch (OperationCanceledException)
        {
            // Klienten lukkede forbindelsen - helt normalt
        }

        return Results.Empty;
    }
}