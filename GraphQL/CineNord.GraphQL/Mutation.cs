using System.Security.Claims;
using CineNord.GraphQL.Auth;
using CineNord.GraphQL.Data;
using CineNord.GraphQL.Models;
using CineNord.GraphQL.Sharding;
using CineNord.GraphQL.Validation;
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
        username = InputValidator.RequiredText(username, "username", 50);
        if (password.Length is 0 or > 100) throw InputValidator.Invalid("password skal være 1-100 tegn.");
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

    // Kun for loggede ind: opret kunde. Nyt id -> hash -> kunden gemmes i den shard, id'et peger paa.
    [Authorize]
    public Task<Customer> CreateCustomer(CreateCustomerInput input, [Service] ShardRepository repo)
    {
        var name = InputValidator.RequiredText(input.Name, "name", 100);
        var email = InputValidator.Email(input.Email);
        return repo.CreateCustomerAsync(name, email);
    }

    // Kun for loggede ind: tilfoej anmeldelse. Gemmes i samme shard som kunden.
    [Authorize]
    public async Task<Review> AddReview(AddReviewInput input, [Service] ShardRepository repo)
    {
        var title = InputValidator.RequiredText(input.MovieTitle, "movieTitle", 200);
        var rating = InputValidator.Rating(input.Rating);
        var comment = InputValidator.OptionalText(input.Comment, "comment", 1000);

        return await repo.AddReviewAsync(input.CustomerId, title, rating, comment)
            ?? throw new GraphQLException(ErrorBuilder.New()
                .SetMessage("Kunden findes ikke.")
                .SetCode("CUSTOMER_NOT_FOUND")
                .Build());
    }
}

public record CreateCustomerInput(string Name, string Email);

public record AddReviewInput(Guid CustomerId, string MovieTitle, int Rating, string? Comment);
