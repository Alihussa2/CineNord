using System.Text;
using CineNord.Rest.Data;
using CineNord.Rest.Models;
using CineNord.Rest.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

// PostgreSQL (rest_db) og Redis (blacklist til JWT-revocation)
builder.Services.AddDbContext<RestDbContext>(o =>
    o.UseNpgsql(builder.Configuration.GetConnectionString("Default")));
builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
    ConnectionMultiplexer.Connect(builder.Configuration.GetConnectionString("Redis")!));

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// JWT-nøglen kommer fra miljøvariablen Jwt__Key (sat i launchSettings.json under udvikling)
var jwtKey = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException("Miljøvariablen Jwt__Key mangler");

// Login: hashing af passwords og oprettelse af JWT
builder.Services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddSingleton<TokenService>();

// Tjekker JWT'en i "Authorization: Bearer ..." ved hvert kald
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;   // behold navnene sub, role og jti
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ValidateIssuerSigningKey = true,
            ClockSkew = TimeSpan.Zero,   // udløber præcis efter 15 minutter
            NameClaimType = "name",
            RoleClaimType = "role"
        };

        // Revocation: afvis tokens, der er logget ud (blacklist i Redis)
        o.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var redis = context.HttpContext.RequestServices
                    .GetRequiredService<IConnectionMultiplexer>();
                var jti = context.Principal?.FindFirst("jti")?.Value;

                if (jti is null || await redis.GetDatabase().KeyExistsAsync($"blacklist:{jti}"))
                    context.Fail("Token is revoked");
            }
        };
    });
builder.Services.AddAuthorization();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<RestDbContext>();
    db.Database.EnsureCreated();

    // Testbrugere. Passwords gemmes kun som hash
    if (!db.Users.Any())
    {
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
        var admin = new User { Username = "admin", Role = "admin" };
        admin.PasswordHash = hasher.HashPassword(admin, "Admin123!");
        var kunde = new User { Username = "kunde", Role = "user" };
        kunde.PasswordHash = hasher.HashPassword(kunde, "Kunde123!");
        db.Users.AddRange(admin, kunde);
        db.SaveChanges();
    }
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Sikkerheds- og cache-headers på alle svar fra API'et
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/v1"))
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'";
            headers.XContentTypeOptions = "nosniff";

            // Links afhænger af, om man er logget ind, så cachen skal skelne mellem dem
            headers.Vary = "Authorization";

            // Kun GET-svar til gæster må caches (60 sekunder)
            var canCache = HttpMethods.IsGet(context.Request.Method)
                && context.Response.StatusCode == 200
                && !context.Request.Headers.ContainsKey("Authorization");
            headers.CacheControl = canCache ? "public, max-age=60" : "no-store";

            return Task.CompletedTask;
        });
    }

    await next();
});

app.UseAuthentication();   // hvem er du?
app.UseAuthorization();    // hvad må du?

app.MapControllers();

// Tjek at databaserne svarer: GET http://localhost:5101/health
app.MapGet("/health", async (RestDbContext db, IConnectionMultiplexer redis) => new
{
    postgres = await db.Database.CanConnectAsync(),
    redis = redis.IsConnected
});

app.Run();
