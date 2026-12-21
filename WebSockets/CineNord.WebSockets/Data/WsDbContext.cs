using Microsoft.EntityFrameworkCore;

namespace CineNord.WebSockets.Data;

public class WsDbContext(DbContextOptions<WsDbContext> options) : DbContext(options)
{
    public DbSet<Screening> Screenings => Set<Screening>();
    public DbSet<Seat> Seats => Set<Seat>();
    public DbSet<SeatHold> SeatHolds => Set<SeatHold>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SeatHold>(hold =>
        {
            // Primaernoeglen garanterer hoejst een reservation pr. saede pr. forestilling
            hold.HasKey(h => new { h.ScreeningId, h.SeatId });
            hold.Property(h => h.ClientId).HasMaxLength(50);
            hold.HasOne<Screening>().WithMany().HasForeignKey(h => h.ScreeningId);
            hold.HasOne<Seat>().WithMany().HasForeignKey(h => h.SeatId);
        });

        // Testdata: sal 1 har saede 1-30, sal 2 har saede 31-50
        modelBuilder.Entity<Screening>().HasData(
            new Screening { Id = 7, MovieTitle = "Nordlys", HallNumber = 1, StartsAt = new DateTime(2027, 2, 1, 19, 0, 0, DateTimeKind.Utc) },
            new Screening { Id = 8, MovieTitle = "Den sidste faerge", HallNumber = 2, StartsAt = new DateTime(2027, 2, 1, 21, 0, 0, DateTimeKind.Utc) });

        modelBuilder.Entity<Seat>().HasData(Enumerable.Range(1, 50).Select(id =>
        {
            var hall = id <= 30 ? 1 : 2;
            var index = hall == 1 ? id - 1 : id - 31;
            return new Seat { Id = id, HallNumber = hall, Row = ((char)('A' + index / 10)).ToString(), Number = index % 10 + 1 };
        }));
    }
}
