namespace CineNord.Sse.Models;

// Ét sæde-event: et sæde i en forestilling blev reserveret, frigivet eller købt.
// Felterne matcher gRPC's SeatUpdate (seat_id, status, by_client).
public class SeatEvent
{
    // Stigende id. Sendes som "id:" i SSE, så klienten kan fortsætte via Last-Event-ID.
    public long Id { get; set; }

    public int ScreeningId { get; set; }
    public int SeatId { get; set; }

    // "Held", "Released" eller "Booked"
    public string Status { get; set; } = "";

    public string ClientId { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}