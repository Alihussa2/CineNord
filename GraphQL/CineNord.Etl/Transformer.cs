using System.Security.Cryptography;

namespace CineNord.Etl;

public record TargetCustomer(Guid CustomerId, string Name, string Email, DateTime CreatedAt, short SourceShard);

// SourceShard + SourceReviewId er reviewets globale noegle i warehouse (loeser id-konflikten).
public record TargetReview(short SourceShard, long SourceReviewId, Guid CustomerId, string MovieTitle,
    short Rating, string? Comment, DateTime CreatedAt);

public record TransformResult(List<TargetCustomer> Customers, List<TargetReview> Reviews, List<string> Warnings);

// TRANSFORM: goer data fra de 3 shards klar til warehouse-modellen.
public static class Transformer
{
    public static TransformResult Transform(ShardData[] shards)
    {
        var warnings = new List<string>();

        // 1) Kunder: rens felterne. Et kunde-id maa kun findes i EN shard.
        //    Findes det i flere (fx efter en fejl), beholdes den kopi, der ligger i den shard,
        //    hash-funktionen peger paa, og de andre rapporteres.
        var customers = new List<TargetCustomer>();
        foreach (var group in shards.SelectMany(s => s.Customers).GroupBy(c => c.Id))
        {
            var copies = group.ToList();
            var expected = ShardFor(group.Key, shards.Length);
            var chosen = copies.FirstOrDefault(c => c.Shard == expected) ?? copies.OrderBy(c => c.Shard).First();

            if (copies.Count > 1)
                warnings.Add($"Kunde {group.Key} fandtes i shard {string.Join(", ", copies.Select(c => c.Shard))}. Beholdt shard {chosen.Shard}.");
            else if (chosen.Shard != expected)
                warnings.Add($"Kunde {group.Key} ligger i shard {chosen.Shard}, men hash peger paa shard {expected}.");

            customers.Add(new TargetCustomer(
                chosen.Id,
                chosen.Name.Trim(),
                chosen.Email.Trim().ToLowerInvariant(),
                ToUtc(chosen.CreatedAt),
                (short)chosen.Shard));
        }

        // 2) Anmeldelser: samme review-id kan findes i flere shards (id-konflikt).
        //    Noeglen bliver derfor (shard, id). Anmeldelser hvis kunde ikke er med, springes over.
        var keptCustomers = customers.ToDictionary(c => c.CustomerId, c => c.SourceShard);
        var reviews = new List<TargetReview>();
        foreach (var r in shards.SelectMany(s => s.Reviews))
        {
            if (!keptCustomers.TryGetValue(r.CustomerId, out var customerShard) || customerShard != r.Shard)
            {
                warnings.Add($"Review {r.Id} i shard {r.Shard} peger paa kunde {r.CustomerId}, som ikke findes i samme shard. Sprunget over.");
                continue;
            }

            var comment = string.IsNullOrWhiteSpace(r.Comment) ? null : r.Comment.Trim();
            reviews.Add(new TargetReview((short)r.Shard, r.Id, r.CustomerId, r.MovieTitle.Trim(),
                r.Rating, comment, ToUtc(r.CreatedAt)));
        }

        return new TransformResult(customers, reviews, warnings);
    }

    // Samme hash som ShardRouter i GraphQL-API'et: SHA-256(customerId) % antal shards.
    public static int ShardFor(Guid customerId, int shardCount)
    {
        var hash = SHA256.HashData(customerId.ToByteArray());
        return (int)(BitConverter.ToUInt32(hash, 0) % (uint)shardCount);
    }

    private static DateTime ToUtc(DateTime d) => d.Kind == DateTimeKind.Utc ? d : DateTime.SpecifyKind(d, DateTimeKind.Utc);
}
