using Npgsql;

namespace CineNord.Etl;

public record SourceCustomer(Guid Id, string Name, string Email, DateTime CreatedAt, int Shard);

public record SourceReview(long Id, Guid CustomerId, string MovieTitle, short Rating, string? Comment, DateTime CreatedAt, int Shard);

public record ShardData(int Shard, List<SourceCustomer> Customers, List<SourceReview> Reviews);

// EXTRACT: laeser alle kunder og anmeldelser fra hver af de 3 shards.
// Hvis en shard ikke kan laeses, stopper hele koerslen, saa warehouse aldrig faar halve data.
public static class Extractor
{
    public static async Task<ShardData[]> ExtractAllAsync(IReadOnlyList<string> shardConnectionStrings)
    {
        var tasks = shardConnectionStrings.Select((cs, shard) => ExtractShardAsync(cs, shard));
        return await Task.WhenAll(tasks);
    }

    private static async Task<ShardData> ExtractShardAsync(string connectionString, int shard)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();

        // REPEATABLE READ: kunder og anmeldelser laeses fra samme oejebliksbillede af shard'en
        await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead);

        var customers = new List<SourceCustomer>();
        await using (var cmd = new NpgsqlCommand("SELECT id, name, email, created_at FROM customers", conn, tx))
        await using (var r = await cmd.ExecuteReaderAsync())
        {
            while (await r.ReadAsync())
                customers.Add(new SourceCustomer(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetDateTime(3), shard));
        }

        var reviews = new List<SourceReview>();
        await using (var cmd = new NpgsqlCommand(
            "SELECT id, customer_id, movie_title, rating, comment, created_at FROM reviews", conn, tx))
        await using (var r = await cmd.ExecuteReaderAsync())
        {
            while (await r.ReadAsync())
                reviews.Add(new SourceReview(r.GetInt64(0), r.GetGuid(1), r.GetString(2), r.GetInt16(3),
                    r.IsDBNull(4) ? null : r.GetString(4), r.GetDateTime(5), shard));
        }

        await tx.CommitAsync();
        return new ShardData(shard, customers, reviews);
    }
}
