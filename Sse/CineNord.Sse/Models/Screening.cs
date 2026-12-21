namespace CineNord.Sse.Models;

// En forestilling. Bruges til at tjekke, at forestillingen findes (ellers 404).
public class Screening
{
    public int Id { get; set; }
    public string MovieTitle { get; set; } = "";
    public string AuditoriumName { get; set; } = "";
    public DateTime StartsAt { get; set; }
}