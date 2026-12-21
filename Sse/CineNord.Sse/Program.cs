using CineNord.Sse.Data;
using CineNord.Sse.Endpoints;
using CineNord.Sse.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// PostgreSQL (sse_db)
builder.Services.AddDbContext<SseDbContext>(o =>
    o.UseNpgsql(builder.Configuration.GetConnectionString("Default")));

// Laver demo-events (slås fra med "Simulator": { "Enabled": false })
builder.Services.AddHostedService<SeatSimulator>();

var app = builder.Build();

// Opret tabeller og seed-data første gang
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<SseDbContext>();
    db.Database.EnsureCreated();
}

// Sikkerheds-headers (XSS): browseren må ikke gætte indholdstypen,
// og siden må kun køre scripts fra vores egen server (ingen inline-scripts)
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["Content-Security-Policy"] = "default-src 'self'; frame-ancestors 'none'; base-uri 'none'";
    await next();
});

// http://localhost:5106 viser wwwroot/index.html
app.UseDefaultFiles();
app.UseStaticFiles();

// GET http://localhost:5106/v1/screenings/7/seat-events
app.MapSeatEvents();

app.MapGet("/health", async (SseDbContext db) => new { postgres = await db.Database.CanConnectAsync() });

app.Run();