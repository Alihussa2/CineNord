using CineNord.WebSockets.Data;
using CineNord.WebSockets.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContextFactory<WsDbContext>(o =>
    o.UseNpgsql(builder.Configuration.GetConnectionString("Default")));
builder.Services.AddSingleton<SeatBroadcaster>();
builder.Services.AddSingleton<SeatHoldService>();
builder.Services.AddSingleton<SeatingSocketHandler>();
builder.Services.AddHostedService<ExpiredHoldCleaner>();

var app = builder.Build();

// Opretter tabeller og testdata foerste gang
await using (var scope = app.Services.CreateAsyncScope())
    await scope.ServiceProvider.GetRequiredService<WsDbContext>().Database.EnsureCreatedAsync();

// Beskytter mod CSRF (Cross-Site WebSocket Hijacking): browsere sender altid Origin, og fremmede sider afvises med 403.
// Klienter uden Origin, fx Postman, er tilladt.
var webSocketOptions = new WebSocketOptions();
foreach (var origin in app.Configuration.GetSection("AllowedOrigins").Get<string[]>() ?? [])
    webSocketOptions.AllowedOrigins.Add(origin);
app.UseWebSockets(webSocketOptions);

// ws://localhost:5105/ws/seating
app.Map("/ws/seating", async (HttpContext context, SeatingSocketHandler handler) =>
{
    if (!context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }

    using var socket = await context.WebSockets.AcceptWebSocketAsync();
    await handler.HandleAsync(socket, context.RequestAborted);
});

app.MapGet("/health", async (WsDbContext db) => new { postgres = await db.Database.CanConnectAsync() });

app.Run();
