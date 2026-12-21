using CineNord.GraphQL;
using CineNord.GraphQL.Auth;
using CineNord.GraphQL.Data;
using CineNord.GraphQL.Sharding;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

// Users ligger i graphql_auth, hashede tokens i Redis, kunder og anmeldelser i 3 shards
builder.Services.AddDbContext<AuthDbContext>(o =>
    o.UseNpgsql(builder.Configuration.GetConnectionString("Auth")));
builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
    ConnectionMultiplexer.Connect(builder.Configuration.GetConnectionString("Redis")!));
builder.Services.AddSingleton<ShardRouter>();
builder.Services.AddSingleton<ShardRepository>();
builder.Services.AddSingleton<TokenService>();

// Bearer-token-login: tokenet slaas op (som SHA-256-hash) i Redis
builder.Services
    .AddAuthentication(BearerTokenHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, BearerTokenHandler>(BearerTokenHandler.SchemeName, null);
builder.Services.AddAuthorization();

builder.Services
    .AddGraphQLServer()
    .AddAuthorization()
    .AddQueryType<Query>()
    .AddMutationType<Mutation>();

var app = builder.Build();

// Opret tabeller i shards og graphql_auth + testbruger
using (var scope = app.Services.CreateScope())
{
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    await ShardSchema.EnsureCreatedAsync(scope.ServiceProvider.GetRequiredService<ShardRouter>(), logger);
    await AuthSeeder.SeedAsync(scope.ServiceProvider.GetRequiredService<AuthDbContext>(), app.Configuration, logger);
    await DemoDataSeeder.SeedIfEmptyAsync(scope.ServiceProvider.GetRequiredService<ShardRepository>(), app.Configuration, logger);
}

app.UseAuthentication();
app.UseAuthorization();

// GraphQL: http://localhost:5103/graphql
app.MapGraphQL();

app.MapGet("/health", async (AuthDbContext db, IConnectionMultiplexer redis, ShardRouter router) =>
{
    var shards = new List<bool>();
    foreach (var cs in router.AllShards)
    {
        try { await using var c = new NpgsqlConnection(cs); await c.OpenAsync(); shards.Add(true); }
        catch { shards.Add(false); }
    }
    return new { auth = await db.Database.CanConnectAsync(), redis = redis.IsConnected, shards };
});

app.Run();
