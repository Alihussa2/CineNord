using CineNord.Sse.Models;
using Microsoft.EntityFrameworkCore;

namespace CineNord.Sse.Data;

// DbContext = vores forbindelse til databasen "sse_db" via EF Core.
// EF Core oversætter C#-kode (LINQ) til SQL, så vi aldrig skriver SQL selv.
// "options" indeholder connection string fra appsettings.json (sættes op i Program.cs).
public class SseDbContext(DbContextOptions<SseDbContext> options) : DbContext(options)
{
    // DbSet = en tabel. Hver property her bliver til en tabel i databasen.
    public DbSet<Screening> Screenings => Set<Screening>();
    public DbSet<SeatEvent> SeatEvents => Set<SeatEvent>();

    // Her beskriver vi ekstra regler for tabellerne, før de oprettes
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Index på (ScreeningId, Id). Endpointet spørger hele tiden:
        // "giv mig nye events for forestilling X med id større end Y".
        // Indexet gør, at databasen finder dem hurtigt uden at læse hele tabellen.
        modelBuilder.Entity<SeatEvent>()
            .HasIndex(e => new { e.ScreeningId, e.Id });

        // Max længde på tekstfelterne (bliver til varchar(20) og varchar(100) i databasen).
        // Det beskytter mod alt for store værdier.
        modelBuilder.Entity<SeatEvent>()
            .Property(e => e.Status)
            .HasMaxLength(20);

        modelBuilder.Entity<SeatEvent>()
            .Property(e => e.ClientId)
            .HasMaxLength(100);

        // Seed-data: 10 forestillinger, som indsættes automatisk, når tabellen oprettes.
        // Samme film og sale som i REST-API'ets testdata, så demoen hænger sammen.
        // day = 1. december 2026 kl. 00:00 (UTC). AddHours(14) = kl. 14:00 osv.
        var day = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        modelBuilder.Entity<Screening>().HasData(
            new Screening { Id = 1,  MovieTitle = "Dune: Part Two", AuditoriumName = "CineNord Palads - Sal 1",    StartsAt = day.AddHours(14) },
            new Screening { Id = 2,  MovieTitle = "Oppenheimer",    AuditoriumName = "CineNord Palads - Sal 2",    StartsAt = day.AddHours(17) },
            new Screening { Id = 3,  MovieTitle = "Inside Out 2",   AuditoriumName = "CineNord Bruuns - Sal 1",    StartsAt = day.AddHours(20) },
            new Screening { Id = 4,  MovieTitle = "Gladiator II",   AuditoriumName = "CineNord Bruuns - Sal 2",    StartsAt = day.AddHours(14) },
            new Screening { Id = 5,  MovieTitle = "Wicked",         AuditoriumName = "CineNord Rosengård - Sal 1", StartsAt = day.AddHours(17) },
            new Screening { Id = 6,  MovieTitle = "Interstellar",   AuditoriumName = "CineNord Rosengård - Sal 2", StartsAt = day.AddHours(20) },
            new Screening { Id = 7,  MovieTitle = "The Batman",     AuditoriumName = "CineNord Kennedy - Sal 1",   StartsAt = day.AddHours(14) },
            new Screening { Id = 8,  MovieTitle = "Barbie",         AuditoriumName = "CineNord Kennedy - Sal 2",   StartsAt = day.AddHours(17) },
            new Screening { Id = 9,  MovieTitle = "Druk",           AuditoriumName = "CineNord Vest - Sal 1",      StartsAt = day.AddHours(20) },
            new Screening { Id = 10, MovieTitle = "Flow",           AuditoriumName = "CineNord Vest - Sal 2",      StartsAt = day.AddHours(14) }
        );
    }
}
