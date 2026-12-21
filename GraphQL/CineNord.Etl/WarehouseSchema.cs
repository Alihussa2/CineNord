using Npgsql;

namespace CineNord.Etl;

// Destinationen: en samlet database (warehouse) med data fra alle 3 shards.
//
// Id-konflikter:
// - customers.id er en UUID og er allerede unik paa tvaers af shards, saa den genbruges.
// - reviews.id er en lokal taeller i hver shard: shard 0, 1 og 2 har alle en review med id 1.
//   Warehouse giver derfor hver review sit EGET id (review_id), og husker hvor den kom fra
//   i (source_shard, source_review_id). Den kombination er UNIQUE, og det er den,
//   upsert'en bruger, saa en genkoersel opdaterer raekken i stedet for at lave en dublet.
public static class WarehouseSchema
{
    private const string Ddl = """
        CREATE TABLE IF NOT EXISTS customers (
            customer_id     UUID         PRIMARY KEY,
            name            VARCHAR(100) NOT NULL,
            email           VARCHAR(254) NOT NULL,
            created_at      TIMESTAMPTZ  NOT NULL,
            source_shard    SMALLINT     NOT NULL,
            etl_loaded_at   TIMESTAMPTZ  NOT NULL DEFAULT now(),
            etl_updated_at  TIMESTAMPTZ  NOT NULL DEFAULT now()
        );

        CREATE TABLE IF NOT EXISTS reviews (
            review_id         BIGINT        GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
            source_shard      SMALLINT      NOT NULL,
            source_review_id  BIGINT        NOT NULL,
            customer_id       UUID          NOT NULL REFERENCES customers(customer_id) ON DELETE CASCADE,
            movie_title       VARCHAR(200)  NOT NULL,
            rating            SMALLINT      NOT NULL CHECK (rating BETWEEN 1 AND 5),
            comment           VARCHAR(1000),
            created_at        TIMESTAMPTZ   NOT NULL,
            etl_loaded_at     TIMESTAMPTZ   NOT NULL DEFAULT now(),
            etl_updated_at    TIMESTAMPTZ   NOT NULL DEFAULT now(),
            CONSTRAINT uq_reviews_source UNIQUE (source_shard, source_review_id)
        );

        CREATE INDEX IF NOT EXISTS ix_reviews_customer_id ON reviews(customer_id);

        -- Log over hver ETL-koersel
        CREATE TABLE IF NOT EXISTS etl_runs (
            run_id             BIGINT       GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
            started_at         TIMESTAMPTZ  NOT NULL,
            finished_at        TIMESTAMPTZ  NOT NULL,
            customers_inserted INT NOT NULL,
            customers_updated  INT NOT NULL,
            customers_deleted  INT NOT NULL,
            reviews_inserted   INT NOT NULL,
            reviews_updated    INT NOT NULL,
            reviews_deleted    INT NOT NULL
        );
        """;

    public static async Task EnsureCreatedAsync(NpgsqlConnection conn, NpgsqlTransaction tx)
    {
        await using var cmd = new NpgsqlCommand(Ddl, conn, tx);
        await cmd.ExecuteNonQueryAsync();
    }
}
