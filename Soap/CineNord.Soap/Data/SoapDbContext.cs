using CineNord.Soap.Models;
using Microsoft.EntityFrameworkCore;

namespace CineNord.Soap.Data;

public class SoapDbContext(DbContextOptions<SoapDbContext> options) : DbContext(options)
{
    public DbSet<Screening> Screenings => Set<Screening>();
    public DbSet<Seat> Seats => Set<Seat>();
    public DbSet<Booking> Bookings => Set<Booking>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Screening>(e =>
        {
            e.Property(s => s.MovieTitle).HasMaxLength(200);
            e.Property(s => s.CinemaName).HasMaxLength(100);
        });

        modelBuilder.Entity<Seat>(e =>
        {
            e.Property(s => s.RowLetter).HasMaxLength(2);
            // Samme saede kan ikke findes to gange i samme forestilling
            e.HasIndex(s => new { s.ScreeningId, s.RowLetter, s.SeatNumber }).IsUnique();
        });

        modelBuilder.Entity<Booking>(e =>
        {
            e.Property(b => b.CustomerEmail).HasMaxLength(254);
            e.HasOne(b => b.Seat).WithMany().HasForeignKey(b => b.SeatId).OnDelete(DeleteBehavior.Restrict);

            // Kun EN aktiv booking pr. saede. Databasen haandhaever det selv,
            // saa to samtidige CreateBooking-kald ikke kan dobbeltbooke (partial unique index).
            e.HasIndex(b => b.SeatId)
                .IsUnique()
                .HasFilter("\"Status\" = 0")
                .HasDatabaseName("IX_Bookings_SeatId_Active");
        });
    }
}
