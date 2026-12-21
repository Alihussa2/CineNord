using Npgsql;

namespace CineNord.GraphQL.Sharding;

// Opretter samme tabeller i alle 3 shards, saa de har ens struktur.
// Koeres ved opstart. IF NOT EXISTS goer det sikkert at koere flere gange.
//
// customers.id (UUID) er sharding-noeglen: ShardRouter hasher den og vaelger shard.
// En anmeldelse ligger altid i samme shard som sin kunde, saa foreign key'en virker.
// reviews.id er en lokal IDENTITY pr. shard, saa to shards kan have samme review-id.
// Den konflikt loeser ETL'en ved at bruge (source_shard, source_review_id) som noegle.
public static class ShardSchema
{
    private const string Ddl = """
        CREATE TABLE IF NOT EXISTS customers (
            id          UUID         PRIMARY KEY,
            name        VARCHAR(100) NOT NULL,
            email       VARCHAR(254) NOT NULL,
            created_at  TIMESTAMPTZ  NOT NULL DEFAULT now()
        );

        CREATE TABLE IF NOT EXISTS reviews (
            id           BIGINT        GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
            customer_id  UUID          NOT NULL REFERENCES customers(id) ON DELETE CASCADE,
            movie_title  VARCHAR(200)  NOT NULL,
            rating       SMALLINT      NOT NULL CHECK (rating BETWEEN 1 AND 5),
            comment      VARCHAR(1000),
            created_at   TIMESTAMPTZ   NOT NULL DEFAULT now()
        );

        CREATE INDEX IF NOT EXISTS ix_reviews_customer_id ON reviews(customer_id);
        """;

    public static async Task EnsureCreatedAsync(ShardRouter router, ILogger logger)
    {
        for (var i = 0; i < router.ShardCount; i++)
        {
            await using var conn = new NpgsqlConnection(router.AllShards[i]);
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(Ddl, conn);
            await cmd.ExecuteNonQueryAsync();
            logger.LogInformation("Shard {Index}: skema klar", i);
        }
    }
}
