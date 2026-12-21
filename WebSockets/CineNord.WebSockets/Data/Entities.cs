namespace CineNord.WebSockets.Data;

// En forestilling foregaar i en sal
public class Screening
{
    public int Id { get; set; }
    public required string MovieTitle { get; set; }
    public int HallNumber { get; set; }
    public DateTime StartsAt { get; set; }
}

// Et fysisk saede i en sal
public class Seat
{
    public int Id { get; set; }
    public int HallNumber { get; set; }
    public required string Row { get; set; }
    public int Number { get; set; }
}

// En midlertidig reservation af et saede til en forestilling
public class SeatHold
{
    public int ScreeningId { get; set; }
    public int SeatId { get; set; }
    public required string ClientId { get; set; }
    public DateTime ExpiresAt { get; set; }
}
