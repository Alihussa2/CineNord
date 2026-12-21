using System.ServiceModel;
using System.Text.RegularExpressions;
using CineNord.Soap.Contracts;
using CineNord.Soap.Data;
using CineNord.Soap.Faults;
using CineNord.Soap.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CineNord.Soap.Services;

// Implementering af SOAP-operationerne.
//
// Sikkerhed:
//  - SQL-injection: al databaseadgang gaar gennem EF Core/LINQ, som sender vaerdierne
//    som parametre (@p0, @p1 ...). Der bygges aldrig SQL ved at saette strenge sammen.
//  - XSS: input valideres (id > 0, e-mail-format, laengde, ingen < > " '), og alt output
//    serialiseres af DataContractSerializer, som XML-encoder tegn som < og & automatisk.
//  - Fejl: kendte fejl sendes som typede faults. Uventede fejl fanges i Execute() og sendes
//    som en generel fault UDEN stack trace eller interne detaljer (sikkerhed via faults).
public partial class BookingService(SoapDbContext db, ILogger<BookingService> logger) : IBookingService
{
    private const int MaxEmailLength = 254;

    public Task<BookingDto> GetBooking(int bookingId) => Execute(async () =>
    {
        RequirePositive(bookingId, nameof(bookingId));

        var booking = await QueryBookings().FirstOrDefaultAsync(b => b.Id == bookingId)
                      ?? throw BookingNotFound(bookingId, $"Booking {bookingId} findes ikke.");

        return ToDto(booking);
    });

    public Task<List<SeatDto>> GetAvailableSeats(int screeningId) => Execute(async () =>
    {
        RequirePositive(screeningId, nameof(screeningId));

        if (!await db.Screenings.AnyAsync(s => s.Id == screeningId))
            throw InvalidInput(nameof(screeningId), $"Forestilling {screeningId} findes ikke.");

        // Ledige saeder = saeder i forestillingen uden en aktiv booking
        return await db.Seats
            .Where(s => s.ScreeningId == screeningId)
            .Where(s => !db.Bookings.Any(b => b.SeatId == s.Id && b.Status == BookingStatus.Active))
            .OrderBy(s => s.RowLetter).ThenBy(s => s.SeatNumber)
            .Select(s => new SeatDto { SeatId = s.Id, RowLetter = s.RowLetter, SeatNumber = s.SeatNumber })
            .ToListAsync();
    });

    public Task<BookingDto> CreateBooking(int screeningId, int seatId, string customerEmail) => Execute(async () =>
    {
        RequirePositive(screeningId, nameof(screeningId));
        RequirePositive(seatId, nameof(seatId));
        var email = ValidateEmail(customerEmail);

        var seat = await db.Seats.FirstOrDefaultAsync(s => s.Id == seatId && s.ScreeningId == screeningId)
                   ?? throw InvalidInput(nameof(seatId), $"Sæde {seatId} findes ikke i forestilling {screeningId}.");

        if (await db.Bookings.AnyAsync(b => b.SeatId == seat.Id && b.Status == BookingStatus.Active))
            throw SeatAlreadyBooked(screeningId, seatId);

        var booking = new Booking { ScreeningId = screeningId, SeatId = seat.Id, CustomerEmail = email };
        db.Bookings.Add(booking);

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // En anden klient naaede at booke saedet lige foer os (unikt index paa aktive bookinger)
            throw SeatAlreadyBooked(screeningId, seatId);
        }

        return ToDto(await QueryBookings().FirstAsync(b => b.Id == booking.Id));
    });

    public Task<BookingDto> CancelBooking(int bookingId) => Execute(async () =>
    {
        RequirePositive(bookingId, nameof(bookingId));

        var booking = await QueryBookings().FirstOrDefaultAsync(b => b.Id == bookingId && b.Status == BookingStatus.Active)
                      ?? throw BookingNotFound(bookingId, $"Der findes ingen aktiv booking med id {bookingId}.");

        booking.Status = BookingStatus.Cancelled;
        booking.CancelledAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        return ToDto(booking);
    });

    // ---------- Hjaelpemetoder ----------

    private IQueryable<Booking> QueryBookings() =>
        db.Bookings.Include(b => b.Screening).Include(b => b.Seat);

    private static BookingDto ToDto(Booking b) => new()
    {
        BookingId = b.Id,
        ScreeningId = b.ScreeningId,
        MovieTitle = b.Screening.MovieTitle,
        CinemaName = b.Screening.CinemaName,
        StartsAt = b.Screening.StartsAt,
        SeatId = b.SeatId,
        Seat = $"{b.Seat.RowLetter}{b.Seat.SeatNumber}",
        CustomerEmail = b.CustomerEmail,
        Status = b.Status.ToString(),
        CreatedAt = b.CreatedAt
    };

    // Koerer en operation og soerger for, at kun kendte faults naar klienten.
    private async Task<T> Execute<T>(Func<Task<T>> operation)
    {
        try
        {
            return await operation();
        }
        catch (FaultException)
        {
            throw; // BookingNotFound, SeatAlreadyBooked og InvalidInput sendes videre som de er
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Uventet fejl i BookingService");
            throw new FaultException(
                new FaultReason("Der opstod en intern fejl. Prøv igen senere."),
                new FaultCode("Server"),
                string.Empty);
        }
    }

    private static void RequirePositive(int value, string field)
    {
        if (value <= 0)
            throw InvalidInput(field, $"{field} skal være et positivt heltal.");
    }

    private static string ValidateEmail(string? email)
    {
        var value = email?.Trim() ?? "";

        if (value.Length == 0)
            throw InvalidInput("customerEmail", "customerEmail skal udfyldes.");
        if (value.Length > MaxEmailLength)
            throw InvalidInput("customerEmail", $"customerEmail må højst være {MaxEmailLength} tegn.");
        // Whitelist af tilladte tegn: afviser bl.a. < > " ' og dermed HTML/script (XSS)
        if (!EmailRegex().IsMatch(value))
            throw InvalidInput("customerEmail", "customerEmail er ikke en gyldig e-mailadresse.");

        return value.ToLowerInvariant();
    }

    [GeneratedRegex(@"^[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}$")]
    private static partial Regex EmailRegex();

    private static FaultException<InvalidInputFault> InvalidInput(string field, string message) =>
        new(new InvalidInputFault { Field = field, Message = message },
            new FaultReason(message), new FaultCode("Client"), string.Empty);

    private static FaultException<BookingNotFoundFault> BookingNotFound(int bookingId, string message) =>
        new(new BookingNotFoundFault { BookingId = bookingId, Message = message },
            new FaultReason(message), new FaultCode("Client"), string.Empty);

    private static FaultException<SeatAlreadyBookedFault> SeatAlreadyBooked(int screeningId, int seatId)
    {
        var message = $"Sæde {seatId} i forestilling {screeningId} er allerede booket.";
        return new(new SeatAlreadyBookedFault { ScreeningId = screeningId, SeatId = seatId, Message = message },
            new FaultReason(message), new FaultCode("Client"), string.Empty);
    }
}
