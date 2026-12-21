using CineNord.Grpc.Data;
using CineNord.Grpc.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContextFactory<GrpcDbContext>(o =>
    o.UseNpgsql(builder.Configuration.GetConnectionString("Default")));
builder.Services.AddSingleton<SeatBroadcaster>();
builder.Services.AddSingleton<SeatHoldService>();
builder.Services.AddHostedService<ExpiredHoldCleaner>();
builder.Services.AddGrpc(o => o.Interceptors.Add<DatabaseErrorInterceptor>());
builder.Services.AddGrpcReflection();

var app = builder.Build();

// Opretter tabeller og testdata foerste gang
await using (var scope = app.Services.CreateAsyncScope())
    await scope.ServiceProvider.GetRequiredService<GrpcDbContext>().Database.EnsureCreatedAsync();

// gRPC: localhost:5104 (HTTP/2). Test i Postman: New -> gRPC -> server reflection
app.MapGrpcService<SeatingGrpcService>();
app.MapGrpcReflectionService();

app.Run();
