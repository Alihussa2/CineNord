using CineNord.Sse.Data;
using CineNord.Sse.Endpoints;
using CineNord.Sse.Services;
using Microsoft.EntityFrameworkCore;

// Program.cs er startpunktet: her sættes API'et op, og her startes det.
var builder = WebApplication.CreateBuilder(args);

// Registrer databasen (dependency injection).
// UseNpgsql = PostgreSQL. Connection string "Default" står i appsettings.json (database sse_db).
// Nu kan SseDbContext bruges som parameter i endpoints og services.
builder.Services.AddDbContext<SseDbContext>(o =>
    o.UseNpgsql(builder.Configuration.GetConnectionString("Default")));

// Start SeatSimulator som baggrundsopgave. Den laver et nyt sæde-event hvert 3. sekund.
builder.Services.AddHostedService<SeatSimulator>();

// Byg selve web-applikationen ud fra opsætningen ovenfor
var app = builder.Build();

// Ved opstart: opret tabellerne og seed-data (de 10 forestillinger), hvis de ikke findes.
// EnsureCreated gør ingenting, hvis databasen allerede er oprettet.
// Vi laver et scope, fordi DbContext kun må leve kort (scoped).
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<SseDbContext>();
    db.Database.EnsureCreated();
}

// Middleware der sætter sikkerheds-headers på ALLE svar:
//   X-Content-Type-Options: nosniff
//     -> browseren må ikke gætte filtypen (fx køre en tekstfil som JavaScript). Beskytter mod XSS.
//   Content-Security-Policy:
//     default-src 'self'     -> siden må kun hente scripts, CSS osv. fra vores egen server (ingen inline-scripts)
//     frame-ancestors 'none' -> siden må ikke vises i en iframe på en anden side (beskytter mod clickjacking)
//     base-uri 'none'        -> en angriber kan ikke ændre, hvor relative links peger hen
// await next() = send requesten videre til resten af pipelinen
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["Content-Security-Policy"] = "default-src 'self'; frame-ancestors 'none'; base-uri 'none'";
    await next();
});

// Vis testsiden: http://localhost:5106 åbner wwwroot/index.html
// UseDefaultFiles = "/" bliver til "/index.html". UseStaticFiles = server filerne i wwwroot.
app.UseDefaultFiles();
app.UseStaticFiles();

// Registrer SSE-endpointet: GET /v1/screenings/{id}/seat-events (se SeatEventsEndpoint.cs)
app.MapSeatEvents();

// Health check: GET /health svarer {"postgres": true}, hvis databasen kan nås
app.MapGet("/health", async (SseDbContext db) => new { postgres = await db.Database.CanConnectAsync() });

// Start API'et (lytter på http://localhost:5106, se launchSettings.json)
app.Run();
