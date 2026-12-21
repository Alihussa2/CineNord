using System.Security.Claims;
using System.Text;
using CineNord.Rest.Models;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CineNord.Rest.Services;

public class TokenService(IConfiguration config)
{
    public int ExpiresSeconds => config.GetValue<int>("Jwt:ExpiresMinutes") * 60;

    public string CreateToken(User user)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(config["Jwt:Key"]!));

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = config["Jwt:Issuer"],
            Audience = config["Jwt:Audience"],
            Expires = DateTime.UtcNow.AddSeconds(ExpiresSeconds),
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
            Subject = new ClaimsIdentity(new[]
            {
                new Claim("sub", user.Id.ToString()),
                new Claim("name", user.Username),
                new Claim("role", user.Role),
                new Claim("jti", Guid.NewGuid().ToString())   // unikt id, bruges ved logout
            })
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }
}
