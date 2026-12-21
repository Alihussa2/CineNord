using CineNord.GraphQL.Models;
using Npgsql;

namespace CineNord.GraphQL.Sharding;

// Al laesning og skrivning mod shards gaar herigennem.
// - Alt der har et customerId gaar direkte til den shard, ShardRouter peger paa.
// - Soegning paa tvaers (reviews) spoerger alle 3 shards og samler resultatet.
// Alle SQL-saetninger bruger parametre ($1, $2 ...), aldrig string-sammensaetning: det forhindrer SQL-injection.
public class ShardRepository(ShardRouter router)
{
    public async Task<Customer?> GetCustomerAsync(Guid id)
    {
        var shard = router.GetShardIndex(id);
        await using var conn = await OpenAsync(shard);
        await using var cmd = new NpgsqlCommand(
            "SELECT id, name, email, created_at FROM customers WHERE id = $1", conn);
        cmd.Parameters.AddWithValue(id);

        await using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() ? ReadCustomer(r, shard) : null;
    }

    public Task<Customer> CreateCustomerAsync(string name, string email) =>
        InsertCustomerAsync(Guid.NewGuid(), name, email);

    // Antal kunder og anmeldelser i hver shard. Viser at data er fordelt paa alle 3.
    public async Task<IReadOnlyList<ShardStats>> GetShardStatsAsync()
    {
        var tasks = Enumerable.Range(0, router.ShardCount).Select(async shard =>
        {
            await using var conn = await OpenAsync(shard);
            await using var cmd = new NpgsqlCommand(
                "SELECT (SELECT count(*) FROM customers), (SELECT count(*) FROM reviews)", conn);
            await using var r = await cmd.ExecuteReaderAsync();
            await r.ReadAsync();
            return new ShardStats(shard, (int)r.GetInt64(0), (int)r.GetInt64(1));
        });
        return await Task.WhenAll(tasks);
    }

    public async Task<Customer> InsertCustomerAsync(Guid id, string name, string email)
    {
        var shard = router.GetShardIndex(id);
        await using var conn = await OpenAsync(shard);
        await using var cmd = new NpgsqlCommand(
            "INSERT INTO customers (id, name, email) VALUES ($1, $2, $3) RETURNING id, name, email, created_at", conn);
        cmd.Parameters.AddWithValue(id);
        cmd.Parameters.AddWithValue(name);
        cmd.Parameters.AddWithValue(email);

        await using var r = await cmd.ExecuteReaderAsync();
        await r.ReadAsync();
        return ReadCustomer(r, shard);
    }

    public async Task<IReadOnlyList<Review>> GetReviewsForCustomerAsync(Guid customerId)
    {
        var shard = router.GetShardIndex(customerId);
        await using var conn = await OpenAsync(shard);
        await using var cmd = new NpgsqlCommand(
            "SELECT id, customer_id, movie_title, rating, comment, created_at FROM reviews " +
            "WHERE customer_id = $1 ORDER BY created_at DESC, id DESC", conn);
        cmd.Parameters.AddWithValue(customerId);
        return await ReadReviewsAsync(cmd, shard);
    }

    // Returnerer null hvis kunden ikke findes (i kundens shard).
    public async Task<Review?> AddReviewAsync(Guid customerId, string movieTitle, short rating, string? comment)
    {
        var shard = router.GetShardIndex(customerId);
        await using var conn = await OpenAsync(shard);
        await using var cmd = new NpgsqlCommand(
            "INSERT INTO reviews (customer_id, movie_title, rating, comment) " +
            "SELECT $1, $2, $3, $4 WHERE EXISTS (SELECT 1 FROM customers WHERE id = $1) " +
            "RETURNING id, customer_id, movie_title, rating, comment, created_at", conn);
        cmd.Parameters.AddWithValue(customerId);
        cmd.Parameters.AddWithValue(movieTitle);
        cmd.Parameters.AddWithValue(rating);
        cmd.Parameters.AddWithValue((object?)comment ?? DBNull.Value);

        var rows = await ReadReviewsAsync(cmd, shard);
        return rows.Count == 0 ? null : rows[0];
    }

    // Soeger i alle 3 shards paa en gang og fletter resultatet (nyeste foerst).
    // Hver shard henter skip + take raekker, saa den samlede side altid er korrekt.
    public async Task<IReadOnlyList<Review>> SearchReviewsAsync(string? movieTitle, int? minRating, int skip, int take)
    {
        var tasks = Enumerable.Range(0, router.ShardCount).Select(async shard =>
        {
            await using var conn = await OpenAsync(shard);
            await using var cmd = new NpgsqlCommand(
                "SELECT id, customer_id, movie_title, rating, comment, created_at FROM reviews " +
                "WHERE ($1::text IS NULL OR movie_title ILIKE $1) AND ($2::int IS NULL OR rating >= $2) " +
                "ORDER BY created_at DESC, id DESC LIMIT $3", conn);
            cmd.Parameters.AddWithValue((object?)ToLikePattern(movieTitle) ?? DBNull.Value);
            cmd.Parameters.AddWithValue((object?)minRating ?? DBNull.Value);
            cmd.Parameters.AddWithValue(skip + take);
            return await ReadReviewsAsync(cmd, shard);
        });

        var perShard = await Task.WhenAll(tasks);
        return perShard.SelectMany(x => x)
            .OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Shard).ThenByDescending(x => x.Id)
            .Skip(skip).Take(take).ToList();
    }

    // "%" og "_" i brugerens tekst skal behandles som almindelige tegn, ikke som wildcards.
    private static string? ToLikePattern(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? null
            : "%" + text.Trim().Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_") + "%";

    private async Task<NpgsqlConnection> OpenAsync(int shard)
    {
        var conn = new NpgsqlConnection(router.AllShards[shard]);
        await conn.OpenAsync();
        return conn;
    }

    private static Customer ReadCustomer(NpgsqlDataReader r, int shard) => new()
    {
        Id = r.GetGuid(0),
        Name = r.GetString(1),
        Email = r.GetString(2),
        CreatedAt = r.GetDateTime(3),
        Shard = shard
    };

    private static async Task<IReadOnlyList<Review>> ReadReviewsAsync(NpgsqlCommand cmd, int shard)
    {
        var list = new List<Review>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            list.Add(new Review
            {
                Id = r.GetInt64(0),
                CustomerId = r.GetGuid(1),
                MovieTitle = r.GetString(2),
                Rating = r.GetInt16(3),
                Comment = r.IsDBNull(4) ? null : r.GetString(4),
                CreatedAt = r.GetDateTime(5),
                Shard = shard
            });
        }
        return list;
    }
}
