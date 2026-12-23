namespace CineNord.Sse.Models;

// Model for en forestilling: én bestemt film, i én sal, på ét tidspunkt.
// EF Core laver en tabel "Screenings" ud fra denne klasse.
// Vi bruger den til at tjekke, at en forestilling findes, før vi starter en stream (ellers 404).
public class Screening
{
    // Primærnøgle (EF Core ved automatisk, at "Id" er nøglen)
    public int Id { get; set; }

    // Filmens titel, fx "The Batman"
    public string MovieTitle { get; set; } = "";

    // Biograf og sal, fx "CineNord Kennedy - Sal 1"
    public string AuditoriumName { get; set; } = "";

    // Hvornår forestillingen starter (gemmes i UTC)
    public DateTime StartsAt { get; set; }
}
