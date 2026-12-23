using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;

namespace CineNord.Rest.Dtos;

// OAuth2 password grant: sendes som x-www-form-urlencoded, ikke JSON.
// Kun grant_type har brug for [FromForm(Name)], fordi navnet har understregning
public class LoginRequest
{
    [Required]
    [FromForm(Name = "grant_type")]
    public string GrantType { get; set; } = "";

    [Required, StringLength(50)]
    public string Username { get; set; } = "";

    [Required, StringLength(100)]
    public string Password { get; set; } = "";
}
