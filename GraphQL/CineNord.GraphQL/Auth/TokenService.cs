using System.Security.Cryptography;
using System.Text;
using StackExchange.Redis;

namespace CineNord.GraphQL.Auth;

// Bearer-tokens: klienten faar et tilfaeldigt token, men Redis gemmer KUN SHA-256-hashen.
// Laekker Redis, kan tokens ikke bruges, fordi hashen ikke kan regnes tilbage.
// Logout = slet hashen i Redis (revocation). Redis-noeglen udloeber ogsaa af sig selv (TTL).
public class TokenService(IConnectionMultiplexer redis, IConfiguration config)
{
    private const string KeyPrefix = "graphql:token:";

    private TimeSpan Lifetime => TimeSpan.FromMinutes(config.GetValue("Auth:TokenLifetimeMinutes", 60));

    public static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    public async Task<string> IssueAsync(int userId, string username)
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        var token = Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        await redis.GetDatabase().StringSetAsync(KeyPrefix + Hash(token), $"{userId}:{username}", Lifetime);
        return token;
    }

    // Returnerer (userId, username) hvis tokenet er gyldigt og ikke logget ud, ellers null.
    public async Task<(int UserId, string Username)?> ValidateAsync(string token)
    {
        var value = await redis.GetDatabase().StringGetAsync(KeyPrefix + Hash(token));
        if (value.IsNullOrEmpty) return null;

        var parts = value.ToString().Split(':', 2);
        return (int.Parse(parts[0]), parts[1]);
    }

    public async Task<bool> RevokeByHashAsync(string tokenHash) =>
        await redis.GetDatabase().KeyDeleteAsync(KeyPrefix + tokenHash);
}
