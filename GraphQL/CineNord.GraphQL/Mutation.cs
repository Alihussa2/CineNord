using System.Security.Claims;
using CineNord.GraphQL.Auth;
using CineNord.GraphQL.Data;
using HotChocolate.Authorization;
using Microsoft.EntityFrameworkCore;

namespace CineNord.GraphQL;

public class Mutation
{
    // Bruges naar brugeren ikke findes, saa et login tager lige lang tid uanset om
    // brugernavnet findes. Ellers kan man gaette brugernavne ud fra svartiden.
    private static readonly string DummyHash = BCrypt.Net.BCrypt.HashPassword("dummy-password");

    // login(username: String!, password: String!): String!
    public async Task<string> Login(
        string username,
        string password,
        [Service] AuthDbContext db,
        [Service] TokenService tokens)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Username == username);
        var ok = BCrypt.Net.BCrypt.Verify(password, user?.PasswordHash ?? DummyHash);

        if (user is null || !ok)
            throw new GraphQLException(ErrorBuilder.New()
                .SetMessage("Forkert brugernavn eller adgangskode.")
                .SetCode("INVALID_CREDENTIALS")
                .Build());

        return await tokens.IssueAsync(user.Id, user.Username);
    }

    // logout: Boolean!  (kraever et gyldigt bearer-token)
    [Authorize]
    public async Task<bool> Logout(ClaimsPrincipal claims, [Service] TokenService tokens)
    {
        var hash = claims.FindFirstValue(BearerTokenHandler.TokenHashClaim);
        return hash is not null && await tokens.RevokeByHashAsync(hash);
    }
}
