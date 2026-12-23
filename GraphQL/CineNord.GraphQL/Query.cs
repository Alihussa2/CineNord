using CineNord.GraphQL.Models;
using CineNord.GraphQL.Sharding;
using CineNord.GraphQL.Validation;

namespace CineNord.GraphQL;

public class Query
{
    // Query 1: en kunde ud fra id. ShardRouter finder selv den rigtige shard.
    public Task<Customer?> Customer(Guid id, [Service] ShardRepository repo) =>
        repo.GetCustomerAsync(id);

    // Query 2: soeg i anmeldelser paa tvaers af alle 3 shards, med paginering.
    public Task<IReadOnlyList<Review>> Reviews(
        [Service] ShardRepository repo,
        string? movieTitle = null,
        int? minRating = null,
        int skip = 0,
        int take = 10)
    {
        var title = InputValidator.OptionalText(movieTitle, "movieTitle", 200);
        if (minRating is not null) InputValidator.Rating(minRating.Value, "minRating");
        var (s, t) = InputValidator.Paging(skip, take);
        return repo.SearchReviewsAsync(title, minRating, s, t);
    }

    // Antal kunder og anmeldelser i hver af de 3 shards.
    public Task<IReadOnlyList<ShardStats>> ShardStats([Service] ShardRepository repo) =>
        repo.GetShardStatsAsync();

    // Hjaelpefelt til demo: hvilken shard et id ville havne i.
    public int ShardFor(Guid customerId, [Service] ShardRouter router) => router.GetShardIndex(customerId);
}
