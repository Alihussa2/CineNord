using Npgsql;

namespace CineNord.Etl;

public record LoadStats(
    int CustomersInserted, int CustomersUpdated, int CustomersDeleted,
    int ReviewsInserted, int ReviewsUpdated, int ReviewsDeleted);

// LOAD: skriver de transformerede data i warehouse.
// - Upsert (INSERT ... ON CONFLICT DO UPDATE) paa den globale noegle: en genkoersel laver aldrig dubletter.
// - Raekker opdateres kun hvis noget faktisk er aendret (IS DISTINCT FROM).
// - Raekker der er slettet i shards, slettes ogsaa i warehouse, saa intet er forkert eller mangler.
// - Det hele sker i EN transaktion: enten lykkes hele koerslen, eller ogsaa aendres intet.
public static class Loader
{
    public static async Task<LoadStats> LoadAsync(NpgsqlConnection conn, NpgsqlTransaction tx, TransformResult data)
    {
        var (cIns, cUpd) = await UpsertCustomersAsync(conn, tx, data.Customers);
        var (rIns, rUpd) = await UpsertReviewsAsync(conn, tx, data.Reviews);
        var rDel = await DeleteRemovedReviewsAsync(conn, tx, data.Reviews);
        var cDel = await DeleteRemovedCustomersAsync(conn, tx, data.Customers);
        return new LoadStats(cIns, cUpd, cDel, rIns, rUpd, rDel);
    }

    private static async Task<(int Inserted, int Updated)> UpsertCustomersAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, List<TargetCustomer> rows)
    {
        const string sql = """
            INSERT INTO customers (customer_id, name, email, created_at, source_shard)
            SELECT * FROM unnest($1::uuid[], $2::text[], $3::text[], $4::timestamptz[], $5::smallint[])
            ON CONFLICT (customer_id) DO UPDATE SET
                name = EXCLUDED.name,
                email = EXCLUDED.email,
                created_at = EXCLUDED.created_at,
                source_shard = EXCLUDED.source_shard,
                etl_updated_at = now()
            WHERE (customers.name, customers.email, customers.created_at, customers.source_shard)
                IS DISTINCT FROM (EXCLUDED.name, EXCLUDED.email, EXCLUDED.created_at, EXCLUDED.source_shard)
            RETURNING (xmax = 0) AS inserted
            """;
        await using var cmd = new NpgsqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue(rows.Select(r => r.CustomerId).ToArray());
        cmd.Parameters.AddWithValue(rows.Select(r => r.Name).ToArray());
        cmd.Parameters.AddWithValue(rows.Select(r => r.Email).ToArray());
        cmd.Parameters.AddWithValue(rows.Select(r => r.CreatedAt).ToArray());
        cmd.Parameters.AddWithValue(rows.Select(r => r.SourceShard).ToArray());
        return await CountInsertedUpdatedAsync(cmd);
    }

    private static async Task<(int Inserted, int Updated)> UpsertReviewsAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, List<TargetReview> rows)
    {
        const string sql = """
            INSERT INTO reviews (source_shard, source_review_id, customer_id, movie_title, rating, comment, created_at)
            SELECT * FROM unnest($1::smallint[], $2::bigint[], $3::uuid[], $4::text[], $5::smallint[], $6::text[], $7::timestamptz[])
            ON CONFLICT (source_shard, source_review_id) DO UPDATE SET
                customer_id = EXCLUDED.customer_id,
                movie_title = EXCLUDED.movie_title,
                rating = EXCLUDED.rating,
                comment = EXCLUDED.comment,
                created_at = EXCLUDED.created_at,
                etl_updated_at = now()
            WHERE (reviews.customer_id, reviews.movie_title, reviews.rating, reviews.comment, reviews.created_at)
                IS DISTINCT FROM (EXCLUDED.customer_id, EXCLUDED.movie_title, EXCLUDED.rating, EXCLUDED.comment, EXCLUDED.created_at)
            RETURNING (xmax = 0) AS inserted
            """;
        await using var cmd = new NpgsqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue(rows.Select(r => r.SourceShard).ToArray());
        cmd.Parameters.AddWithValue(rows.Select(r => r.SourceReviewId).ToArray());
        cmd.Parameters.AddWithValue(rows.Select(r => r.CustomerId).ToArray());
        cmd.Parameters.AddWithValue(rows.Select(r => r.MovieTitle).ToArray());
        cmd.Parameters.AddWithValue(rows.Select(r => r.Rating).ToArray());
        cmd.Parameters.AddWithValue(rows.Select(r => r.Comment).ToArray());
        cmd.Parameters.AddWithValue(rows.Select(r => r.CreatedAt).ToArray());
        return await CountInsertedUpdatedAsync(cmd);
    }

    private static async Task<int> DeleteRemovedReviewsAsync(NpgsqlConnection conn, NpgsqlTransaction tx, List<TargetReview> rows)
    {
        const string sql = """
            DELETE FROM reviews w
            WHERE NOT EXISTS (
                SELECT 1 FROM unnest($1::smallint[], $2::bigint[]) AS s(shard, id)
                WHERE s.shard = w.source_shard AND s.id = w.source_review_id)
            """;
        await using var cmd = new NpgsqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue(rows.Select(r => r.SourceShard).ToArray());
        cmd.Parameters.AddWithValue(rows.Select(r => r.SourceReviewId).ToArray());
        return await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<int> DeleteRemovedCustomersAsync(NpgsqlConnection conn, NpgsqlTransaction tx, List<TargetCustomer> rows)
    {
        await using var cmd = new NpgsqlCommand("DELETE FROM customers WHERE NOT (customer_id = ANY($1))", conn, tx);
        cmd.Parameters.AddWithValue(rows.Select(r => r.CustomerId).ToArray());
        return await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<(int, int)> CountInsertedUpdatedAsync(NpgsqlCommand cmd)
    {
        int inserted = 0, updated = 0;
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            if (r.GetBoolean(0)) inserted++; else updated++;
        }
        return (inserted, updated);
    }
}
