using Microsoft.EntityFrameworkCore;

namespace CineNord.GraphQL.Data;

// Opretter users-tabellen og en testbruger fra appsettings (SeedUser), hvis den mangler.
public static class AuthSeeder
{
    public static async Task SeedAsync(AuthDbContext db, IConfiguration config, ILogger logger)
    {
        await db.Database.EnsureCreatedAsync();

        var username = config["SeedUser:Username"];
        var password = config["SeedUser:Password"];
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password)) return;

        if (await db.Users.AnyAsync(u => u.Username == username)) return;

        db.Users.Add(new User { Username = username, PasswordHash = BCrypt.Net.BCrypt.HashPassword(password) });
        await db.SaveChangesAsync();
        logger.LogInformation("Testbruger '{Username}' oprettet", username);
    }
}
