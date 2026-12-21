using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace CineNord.GraphQL.Auth;

// Laeser "Authorization: Bearer <token>", hasher tokenet og slaar hashen op i Redis.
// Tokenet sendes i en header og ikke i en cookie, saa browseren sender det aldrig automatisk:
// det er det, der beskytter mod CSRF.
public class BearerTokenHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    TokenService tokens) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Bearer";
    public const string TokenHashClaim = "token_hash";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return AuthenticateResult.NoResult();

        var token = header["Bearer ".Length..].Trim();
        if (token.Length == 0) return AuthenticateResult.Fail("Tomt token");

        var user = await tokens.ValidateAsync(token);
        if (user is null) return AuthenticateResult.Fail("Ugyldigt eller logget ud token");

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Value.UserId.ToString()),
            new Claim(ClaimTypes.Name, user.Value.Username),
            new Claim(TokenHashClaim, TokenService.Hash(token))
        };
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName));
    }
}
