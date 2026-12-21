using CineNord.Soap.Models;
using Microsoft.EntityFrameworkCore;

namespace CineNord.Soap.Data;

// Opretter tabellerne og fylder testdata i, hvis databasen er tom.
public static class SeedData
{
    public static async Task InitializeAsync(SoapDbContext db)
    {
        await db.Database.EnsureCreatedAsync();

        if (await db.Screenings.AnyAsync())
            return;

        var screenings = new List<Screening>
        {
            new() { MovieTitle = "Dune: Part Two", CinemaName = "CineNord København", HallNumber = 1, StartsAt = Utc(2027, 1, 10, 19, 0) },
            new() { MovieTitle = "Druk", CinemaName = "CineNord Aarhus", HallNumber = 2, StartsAt = Utc(2027, 1, 11, 20, 30) },
            new() { MovieTitle = "Oppenheimer", CinemaName = "CineNord Odense", HallNumber = 3, StartsAt = Utc(2027, 1, 12, 18, 15) }
        };

        // Hver forestilling faar 3 raekker (A-C) med 5 saeder
        foreach (var screening in screenings)
            foreach (var row in new[] { "A", "B", "C" })
                for (var number = 1; number <= 5; number++)
                    screening.Seats.Add(new Seat { RowLetter = row, SeatNumber = number });

        db.Screenings.AddRange(screenings);
        await db.SaveChangesAsync();

        // To bookinger, saa der er noget at hente med GetBooking
        var first = screenings[0];
        db.Bookings.AddRange(
            new Booking { ScreeningId = first.Id, SeatId = first.Seats[0].Id, CustomerEmail = "anna@example.com" },
            new Booking { ScreeningId = first.Id, SeatId = first.Seats[1].Id, CustomerEmail = "jonas@example.com" });
        await db.SaveChangesAsync();
    }

    private static DateTime Utc(int y, int m, int d, int h, int min) => new(y, m, d, h, min, 0, DateTimeKind.Utc);
}
