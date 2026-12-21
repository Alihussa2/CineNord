using CineNord.Etl;
using Npgsql;

// ETL: Extract fra 3 shards -> Transform (rens + loes id-konflikter) -> Load til warehouse (upsert, ingen dubletter)
// Koer: dotnet run --project GraphQL/CineNord.Etl
string[] shards =
[
    Env("CINENORD_SHARD0", "Host=localhost;Port=5440;Username=cinenord;Password=cinenord;Database=shard0"),
    Env("CINENORD_SHARD1", "Host=localhost;Port=5441;Username=cinenord;Password=cinenord;Database=shard1"),
    Env("CINENORD_SHARD2", "Host=localhost;Port=5442;Username=cinenord;Password=cinenord;Database=shard2")
];
var warehouse = Env("CINENORD_WAREHOUSE", "Host=localhost;Port=5432;Username=cinenord;Password=cinenord;Database=warehouse");

var startedAt = DateTime.UtcNow;

try
{
    // EXTRACT
    var data = await Extractor.ExtractAllAsync(shards);
    foreach (var s in data)
        Console.WriteLine($"Extract shard {s.Shard}: {s.Customers.Count} kunder, {s.Reviews.Count} anmeldelser");

    // TRANSFORM
    var transformed = Transformer.Transform(data);
    Console.WriteLine($"Transform: {transformed.Customers.Count} kunder, {transformed.Reviews.Count} anmeldelser klar");
    foreach (var w in transformed.Warnings) Console.WriteLine($"  Advarsel: {w}");

    // LOAD (en transaktion; advisory lock forhindrer at to ETL-koersler koerer samtidig)
    await using var conn = new NpgsqlConnection(warehouse);
    await conn.OpenAsync();
    await using var tx = await conn.BeginTransactionAsync();
    await using (var lockCmd = new NpgsqlCommand("SELECT pg_advisory_xact_lock(424242)", conn, tx))
        await lockCmd.ExecuteNonQueryAsync();

    await WarehouseSchema.EnsureCreatedAsync(conn, tx);
    var stats = await Loader.LoadAsync(conn, tx, transformed);

    await using (var log = new NpgsqlCommand("""
        INSERT INTO etl_runs (started_at, finished_at, customers_inserted, customers_updated, customers_deleted,
                              reviews_inserted, reviews_updated, reviews_deleted)
        VALUES ($1, now(), $2, $3, $4, $5, $6, $7)
        """, conn, tx))
    {
        log.Parameters.AddWithValue(startedAt);
        log.Parameters.AddWithValue(stats.CustomersInserted);
        log.Parameters.AddWithValue(stats.CustomersUpdated);
        log.Parameters.AddWithValue(stats.CustomersDeleted);
        log.Parameters.AddWithValue(stats.ReviewsInserted);
        log.Parameters.AddWithValue(stats.ReviewsUpdated);
        log.Parameters.AddWithValue(stats.ReviewsDeleted);
        await log.ExecuteNonQueryAsync();
    }

    await tx.CommitAsync();

    Console.WriteLine($"Load kunder:      {stats.CustomersInserted} nye, {stats.CustomersUpdated} opdateret, {stats.CustomersDeleted} slettet");
    Console.WriteLine($"Load anmeldelser: {stats.ReviewsInserted} nye, {stats.ReviewsUpdated} opdateret, {stats.ReviewsDeleted} slettet");

    // KONTROL: warehouse skal svare praecist til shards, og der maa ikke vaere dubletter
    await using var check = new NpgsqlCommand("""
        SELECT (SELECT count(*) FROM customers),
               (SELECT count(*) FROM reviews),
               (SELECT count(*) FROM (SELECT 1 FROM reviews GROUP BY source_shard, source_review_id HAVING count(*) > 1) d)
        """, conn);
    await using var r = await check.ExecuteReaderAsync();
    await r.ReadAsync();
    long whCustomers = r.GetInt64(0), whReviews = r.GetInt64(1), duplicates = r.GetInt64(2);
    var ok = whCustomers == transformed.Customers.Count && whReviews == transformed.Reviews.Count && duplicates == 0;
    Console.WriteLine($"Kontrol: warehouse har {whCustomers} kunder og {whReviews} anmeldelser, {duplicates} dubletter -> {(ok ? "OK" : "FEJL")}");

    Console.WriteLine("ETL faerdig");
    return ok ? 0 : 2;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"ETL fejlede, intet er aendret i warehouse: {ex.Message}");
    return 1;
}

static string Env(string name, string fallback) => Environment.GetEnvironmentVariable(name) ?? fallback;
