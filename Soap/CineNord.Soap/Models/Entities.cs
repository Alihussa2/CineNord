namespace CineNord.Soap.Models;

// Databasetabeller i soap_db (EF Core-entiteter).

public class Screening
{
    public int Id { get; set; }
    public string MovieTitle { get; set; } = "";
    public string CinemaName { get; set; } = "";
    public int HallNumber { get; set; }
    public DateTime StartsAt { get; set; }

    public List<Seat> Seats { get; set; } = [];
}

public class Seat
{
    public int Id { get; set; }
    public int ScreeningId { get; set; }
    public Screening Screening { get; set; } = null!;
    public string RowLetter { get; set; } = "";
    public int SeatNumber { get; set; }
}

public enum BookingStatus
{
    Active = 0,
    Cancelled = 1
}

public class Booking
{
    public int Id { get; set; }
    public int ScreeningId { get; set; }
    public Screening Screening { get; set; } = null!;
    public int SeatId { get; set; }
    public Seat Seat { get; set; } = null!;
    public string CustomerEmail { get; set; } = "";
    public BookingStatus Status { get; set; } = BookingStatus.Active;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CancelledAt { get; set; }
}
