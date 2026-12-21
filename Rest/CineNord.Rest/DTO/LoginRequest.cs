using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;

namespace CineNord.Rest.Dtos;

// OAuth2 password grant: sendes som x-www-form-urlencoded, ikke JSON
public class LoginRequest
{
    [Required]
    [FromForm(Name = "grant_type")]
    public string GrantType { get; set; } = "";

    [Required, StringLength(50)]
    [FromForm(Name = "username")]
    public string Username { get; set; } = "";

    [Required, StringLength(100)]
    [FromForm(Name = "password")]
    public string Password { get; set; } = "";
}
