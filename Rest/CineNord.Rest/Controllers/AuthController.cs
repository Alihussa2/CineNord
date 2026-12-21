using CineNord.Rest.Data;
using CineNord.Rest.Dtos;
using CineNord.Rest.Models;
using CineNord.Rest.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StackExchange.Redis;

namespace CineNord.Rest.Controllers;

[ApiController]
[Route("v1/auth")]
public class AuthController(
    RestDbContext db,
    IPasswordHasher<User> hasher,
    TokenService tokens,
    IConnectionMultiplexer redis) : ControllerBase
{
    // POST /v1/auth/login
    [HttpPost("login")]
    [Consumes("application/x-www-form-urlencoded")]
    public async Task<IActionResult> Login([FromForm] LoginRequest request)
    {
        // Et svar med token må aldrig caches
        Response.Headers.CacheControl = "no-store";

        if (request.GrantType != "password")
            return BadRequest(new { error = "unsupported_grant_type" });

        var user = await db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Username == request.Username);

        // Samme svar ved ukendt bruger og forkert password, så man ikke kan gætte brugernavne
        if (user is null || hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password)
                == PasswordVerificationResult.Failed)
            return Unauthorized(new { error = "Invalid credentials" });

        return Ok(new
        {
            access_token = tokens.CreateToken(user),
            token_type = "Bearer",
            expires_in = tokens.ExpiresSeconds
        });
    }

    // POST /v1/auth/logout
    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout()
    {
        // jti = tokenets unikke id, exp = hvornår det udløber (sekunder siden 1970)
        var jti = User.FindFirst("jti")!.Value;
        var expires = DateTimeOffset.FromUnixTimeSeconds(long.Parse(User.FindFirst("exp")!.Value));
        var remaining = expires - DateTimeOffset.UtcNow;

        // Læg id'et på blacklisten. Redis sletter det selv, når tokenet alligevel er udløbet
        if (remaining > TimeSpan.Zero)
            await redis.GetDatabase().StringSetAsync($"blacklist:{jti}", "revoked", remaining);

        return NoContent();
    }
}
