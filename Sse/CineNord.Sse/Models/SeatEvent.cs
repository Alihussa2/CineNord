namespace CineNord.Sse.Models;

// Model for ét sæde-event: en ændring på ét sæde i én forestilling.
// Eksempel: "kunde sim-3 købte sæde 76 til forestilling 7 kl. 19.16".
// Hver række i tabellen "SeatEvents" bliver sendt som én SSE-besked til klienten.
// Felterne svarer til gRPC's SeatUpdate (seat_id, status, by_client).
public class SeatEvent
{
    // Primærnøgle. Databasen giver hvert event et nyt, stigende tal (1, 2, 3 ...).
    // Det sendes som "id:" i SSE, så vi ved præcis hvilke events klienten allerede har fået.
    // long i stedet for int, fordi der kan komme rigtig mange events.
    public long Id { get; set; }

    // Hvilken forestilling eventet hører til (fx 7 = The Batman)
    public int ScreeningId { get; set; }

    // Hvilket sæde i salen (1-192)
    public int SeatId { get; set; }

    // Hvad der skete med sædet:
    // Held = reserveret midlertidigt, Released = ledigt igen, Booked = købt
    public string Status { get; set; } = "";

    // Hvem der lavede ændringen (kunde/klient-id, fx "sim-3")
    public string ClientId { get; set; } = "";

    // Hvornår det skete. Standardværdi = nu (i UTC)
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
