using CineNord.GraphQL.Sharding;

namespace CineNord.GraphQL.Models;

public class Customer
{
    public Guid Id { get; init; }
    public string Name { get; init; } = "";
    public string Email { get; init; } = "";
    public DateTime CreatedAt { get; init; }

    // Hvilken shard kunden ligger i (0-2). Viser at hash-fordelingen virker.
    public int Shard { get; init; }

    // Feltet "reviews" paa Customer: hentes fra samme shard som kunden.
    public Task<IReadOnlyList<Review>> GetReviews([Service] ShardRepository repo) =>
        repo.GetReviewsForCustomerAsync(Id);
}

public record ShardStats(int Shard, int Customers, int Reviews);

public class Review
{
    // Lokalt id i shardens tabel. Samme id kan findes i flere shards: (Shard, Id) er unik.
    public long Id { get; init; }
    public Guid CustomerId { get; init; }
    public string MovieTitle { get; init; } = "";
    public short Rating { get; init; }
    public string? Comment { get; init; }
    public DateTime CreatedAt { get; init; }
    public int Shard { get; init; }
}
