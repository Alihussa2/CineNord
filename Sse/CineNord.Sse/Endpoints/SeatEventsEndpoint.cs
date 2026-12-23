using System.Text.Json;
using CineNord.Sse.Data;
using Microsoft.EntityFrameworkCore;

namespace CineNord.Sse.Endpoints;

// Her ligger selve SSE-API'et: ét endpoint, der holder forbindelsen åben
// og sender nye sæde-events til klienten, efterhånden som de kommer.
public static class SeatEventsEndpoint
{
    // Indstilling til JSON: Web-standard = camelCase (seatId i stedet for SeatId),
    // så JavaScript i browseren kan læse felterne på den normale måde.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // Registrerer endpointet. Kaldes fra Program.cs med app.MapSeatEvents().
    // {id:int} betyder, at id skal være et tal. "abc" giver automatisk 404.
    public static void MapSeatEvents(this IEndpointRouteBuilder app)
    {
        app.MapGet("/v1/screenings/{id:int}/seat-events", StreamSeatEvents);
    }

    // Metoden der kører, når nogen kalder GET /v1/screenings/{id}/seat-events.
    // Parametrene udfyldes automatisk af ASP.NET:
    //   id          = fra URL'en
    //   lastEventId = fra ?lastEventId=... (valgfri, bruges af Postman)
    //   maxEvents   = fra ?maxEvents=...   (valgfri, bruges af Postman)
    //   ctx         = selve HTTP-requesten og -svaret
    //   db          = databasen (dependency injection)
    //   ct          = bliver "cancelled", når klienten lukker forbindelsen
    private static async Task<IResult> StreamSeatEvents(
        int id,
        string? lastEventId,
        int? maxEvents,
        HttpContext ctx,
        SseDbContext db,
        CancellationToken ct)
    {
        // TRIN 1: Valider input.
        // maxEvents må være tom (= stream for evigt) eller mellem 1 og 1000. Ellers 400 Bad Request.
        if (maxEvents is not null && (maxEvents < 1 || maxEvents > 1000))
            return Results.BadRequest(new { error = "maxEvents skal være mellem 1 og 1000" });

        // TRIN 2: Findes forestillingen?
        // AsNoTracking = vi læser kun, så EF Core skal ikke holde øje med ændringer (hurtigere).
        // FirstOrDefaultAsync giver null, hvis der ikke er nogen med det id. Så svarer vi 404 Not Found.
        // Det skal ske FØR streamen starter, for bagefter kan statuskoden ikke ændres.
        var screening = await db.Screenings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct);
        if (screening is null)
            return Results.NotFound(new { error = $"Forestilling med id {id} findes ikke" });

        // TRIN 3: Find ud af, hvilke events klienten allerede har fået.
        // Når browserens forbindelse ryger, genforbinder den selv og sender headeren
        // "Last-Event-ID" med id'et på det sidste event, den fik.
        // Postman kan ikke sende den automatisk, så den kan også komme som ?lastEventId=...
        // "??" betyder: brug headeren, og hvis den ikke findes, så brug query-parameteren.
        var resumeFrom = ctx.Request.Headers["Last-Event-ID"].FirstOrDefault() ?? lastEventId;
        long lastId;
        if (resumeFrom is null)
        {
            // Første gang klienten forbinder: find det højeste id for forestillingen lige nu.
            // Så sender vi kun events, der kommer EFTER nu, og ikke hele historikken.
            // "?? 0" = hvis der slet ingen events er endnu, så start fra 0.
            lastId = await db.SeatEvents.Where(e => e.ScreeningId == id)
                .MaxAsync(e => (long?)e.Id, ct) ?? 0;
        }
        else if (!long.TryParse(resumeFrom, out lastId) || lastId < 0)
        {
            // Last-Event-ID var ikke et gyldigt tal (fx "abc"), så 400 Bad Request
            return Results.BadRequest(new { error = "Last-Event-ID skal være et tal på 0 eller mere" });
        }

        // TRIN 4: Sæt SSE-headers.
        // text/event-stream fortæller klienten: "det her er en SSE-stream, hold forbindelsen åben".
        // no-cache = svaret må ikke gemmes i en cache, for det er live data.
        ctx.Response.Headers.ContentType = "text/event-stream";
        ctx.Response.Headers.CacheControl = "no-cache";

        // TRIN 5: Send den første besked ("connected") med info om forestillingen.
        // SSE-formatet er ren tekst. Hver besked består af linjer og slutter med en tom linje (\n\n):
        //   retry: 3000      -> hvis forbindelsen ryger, skal browseren prøve igen efter 3 sekunder
        //   event: connected -> navnet på eventet (JavaScript lytter på det navn)
        //   data: {...}      -> selve indholdet som JSON
        var hello = JsonSerializer.Serialize(new
        {
            screening.Id,
            screening.MovieTitle,
            screening.AuditoriumName,
            screening.StartsAt
        }, Json);
        await ctx.Response.WriteAsync($"retry: 3000\nevent: connected\ndata: {hello}\n\n", ct);

        // FlushAsync = send det, der er skrevet, til klienten med det samme
        // (ellers kan ASP.NET holde det i en buffer og sende det senere)
        await ctx.Response.Body.FlushAsync(ct);

        // Tidspunkt for sidste ping, og hvor mange sæde-events vi har sendt (til maxEvents)
        var lastPing = DateTime.UtcNow;
        var sent = 0;

        try
        {
            // TRIN 6: Løkken der holder streamen i gang.
            // Kører indtil klienten lukker forbindelsen (så bliver ct cancelled).
            while (!ct.IsCancellationRequested)
            {
                // Hent nye events for forestillingen: alle med id større end det sidste, vi sendte.
                // OrderBy(Id) = ældste først, så de sendes i rigtig rækkefølge.
                // Take(100) = højst 100 ad gangen, så én runde ikke bliver for stor.
                // EF Core laver parametriseret SQL, så id og lastId kan ikke bruges til SQL-injection.
                var events = await db.SeatEvents
                    .AsNoTracking()
                    .Where(e => e.ScreeningId == id && e.Id > lastId)
                    .OrderBy(e => e.Id)
                    .Take(100)
                    .ToListAsync(ct);

                foreach (var e in events)
                {
                    // Lav eventet om til JSON, fx {"screeningId":7,"seatId":76,"status":"Booked",...}
                    var data = JsonSerializer.Serialize(new
                    {
                        e.ScreeningId,
                        e.SeatId,
                        e.Status,
                        e.ClientId,
                        e.CreatedAt
                    }, Json);

                    // Send eventet i SSE-format:
                    //   id: 22            -> browseren husker det og sender det som Last-Event-ID ved genforbindelse
                    //   event: seat_booked -> navnet bygges af status med små bogstaver (seat_held, seat_released ...)
                    //   data: {...}        -> JSON'en fra ovenfor
                    await ctx.Response.WriteAsync(
                        $"id: {e.Id}\nevent: seat_{e.Status.ToLowerInvariant()}\ndata: {data}\n\n", ct);

                    // Husk det sidste id, så næste runde kun henter nyere events
                    lastId = e.Id;
                    sent++;

                    // Hvis klienten bad om maxEvents (fx 3), og vi har sendt så mange:
                    // send et "done"-event og afslut svaret. Så får Postman et færdigt svar
                    // og kan køre sine tests (det kan den ikke på en stream, der aldrig slutter).
                    if (maxEvents is not null && sent >= maxEvents)
                    {
                        await ctx.Response.WriteAsync("event: done\ndata: {}\n\n", ct);
                        await ctx.Response.Body.FlushAsync(ct);
                        return Results.Empty;
                    }
                }

                // Hvert 15. sekund sendes en kommentar-linje (starter med ":").
                // Klienten ignorerer den, men den viser, at forbindelsen stadig lever,
                // så proxyer og browsere ikke lukker den, fordi den ser død ud.
                if (DateTime.UtcNow - lastPing > TimeSpan.FromSeconds(15))
                {
                    await ctx.Response.WriteAsync(": ping\n\n", ct);
                    lastPing = DateTime.UtcNow;
                }

                // Send alt det skrevne nu, og vent 1 sekund før vi kigger i databasen igen
                await ctx.Response.Body.FlushAsync(ct);
                await Task.Delay(1000, ct);
            }
        }
        catch (OperationCanceledException)
        {
            // Klienten lukkede forbindelsen (fx lukkede fanen eller trykkede Stop).
            // Det er helt normalt for SSE, så vi gør ingenting.
        }

        // Svaret er allerede skrevet direkte til ctx.Response, så vi returnerer ikke mere
        return Results.Empty;
    }
}
