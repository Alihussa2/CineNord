using System.Security.Cryptography;
using System.Text;

namespace CineNord.GraphQL.Sharding;

// Fylder shards med demo-data foerste gang API'et starter (kun hvis ALLE shards er tomme).
// Saa kan man fra et frisk clone med det samme se, at data er fordelt paa alle 3 shards,
// og ETL'en har noget at samle.
//
// Kunde-id'erne er faste (beregnet ud fra kundens nummer), saa fordelingen er den samme
// hver gang. Kunderne indsaettes via ShardRepository, dvs. samme hash-routing som API'et.
public static class DemoDataSeeder
{
    private static readonly string[] Names =
    [
        "Anna Jensen", "Mads Nielsen", "Sofie Hansen", "Oliver Pedersen", "Ida Andersen",
        "Lucas Christensen", "Emma Larsen", "William Soerensen", "Freja Rasmussen", "Noah Joergensen",
        "Clara Petersen", "Elias Madsen", "Alma Kristensen", "Oscar Olsen", "Ella Thomsen",
        "Karl Poulsen", "Agnes Johansen", "Viggo Knudsen", "Laura Moeller", "Aksel Mortensen",
        "Josefine Jakobsen", "Malthe Holm", "Karla Mikkelsen", "Valdemar Frederiksen", "Nora Lund",
        "Alfred Schmidt", "Lærke Eriksen", "Arthur Berg", "Ellen Dahl", "Theo Bach"
    ];

    private static readonly string[] Movies =
    [
        "Nordlys", "Havet kalder", "Den sidste vinter", "Byens skygger", "Sommer i Skagen",
        "Kodenavn Falk", "Stjernestøv", "Ulvetimen", "Den gyldne bro", "Regnvejrsdage"
    ];

    private static readonly string?[] Comments =
    [
        "Fantastisk film!", "God, men lidt for lang.", null, "Flot fotografi.", "Ikke min stil.",
        "Vil gerne se den igen.", null, "Stærke skuespillere."
    ];

    public static async Task SeedIfEmptyAsync(ShardRepository repo, IConfiguration config, ILogger logger)
    {
        if (!config.GetValue("DemoData:Enabled", true)) return;

        var stats = await repo.GetShardStatsAsync();
        if (stats.Any(s => s.Customers > 0)) return;

        var reviews = 0;
        for (var i = 0; i < Names.Length; i++)
        {
            var id = DeterministicGuid($"cinenord-demo-customer-{i}");
            var email = Names[i].Split(' ')[0].ToLowerInvariant().Replace("æ", "ae") + $"{i + 1}@cinenord.dk";
            await repo.InsertCustomerAsync(id, Names[i], email);

            // 1-3 anmeldelser pr. kunde
            for (var j = 0; j < 1 + i % 3; j++)
            {
                var movie = Movies[(i * 3 + j) % Movies.Length];
                var rating = (short)(1 + (i * 7 + j * 3) % 5);
                await repo.AddReviewAsync(id, movie, rating, Comments[(i + j) % Comments.Length]);
                reviews++;
            }
        }

        var after = await repo.GetShardStatsAsync();
        logger.LogInformation("Demo-data oprettet: {Customers} kunder og {Reviews} anmeldelser. Fordeling: {Dist}",
            Names.Length, reviews, string.Join(", ", after.Select(s => $"shard {s.Shard}: {s.Customers} kunder/{s.Reviews} anm.")));
    }

    private static Guid DeterministicGuid(string text) =>
        new(MD5.HashData(Encoding.UTF8.GetBytes(text)));
}
