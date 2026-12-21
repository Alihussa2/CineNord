namespace CineNord.Rest.Models;

public class User
{
    public int Id { get; set; }
    public string Username { get; set; } = "";
    public string PasswordHash { get; set; } = "";   // aldrig selve passwordet
    public string Role { get; set; } = "user";       // "admin" eller "user"
}
