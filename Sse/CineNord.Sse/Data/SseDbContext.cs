using CineNord.Sse.Models;
using Microsoft.EntityFrameworkCore;

namespace CineNord.Sse.Data;

public class SseDbContext(DbContextOptions<SseDbContext> options) : DbContext(options)
{
    public DbSet<Screening> Screenings => Set<Screening>();
    public DbSet<SeatEvent> SeatEvents => Set<SeatEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Hurtig opslag: "giv mig nye events for forestilling X efter id Y"
        modelBuilder.Entity<SeatEvent>()
            .HasIndex(e => new { e.ScreeningId, e.Id });

        modelBuilder.Entity<SeatEvent>()
            .Property(e => e.Status)
            .HasMaxLength(20);

        modelBuilder.Entity<SeatEvent>()
            .Property(e => e.ClientId)
            .HasMaxLength(100);

        // Samme 10 første forestillinger som i REST-API'ets seed-data (id 1-10)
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