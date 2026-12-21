using Microsoft.AspNetCore.WebUtilities;

namespace CineNord.Rest.Services;

// Samme format for alle lister: _links, page og _embedded (HATEOAS og paginering)
public static class Paging
{
    public static object Create(
        string path, string name, IEnumerable<object> items,
        int page, int size, int totalItems, Dictionary<string, string?> filters)
    {
        var totalPages = (int)Math.Ceiling(totalItems / (double)size);

        // Link til en bestemt side. Beholder søgning og filtre, der er udfyldt
        object Link(int number)
        {
            var url = QueryHelpers.AddQueryString(path, filters.Where(f => !string.IsNullOrWhiteSpace(f.Value)));
            url = QueryHelpers.AddQueryString(url, "page", number.ToString());
            return new { href = QueryHelpers.AddQueryString(url, "size", size.ToString()) };
        }

        var links = new Dictionary<string, object>
        {
            ["self"] = Link(page),
            ["first"] = Link(1),
            ["last"] = Link(Math.Max(totalPages, 1))
        };
        if (page > 1) links["prev"] = Link(page - 1);
        if (page < totalPages) links["next"] = Link(page + 1);

        return new
        {
            _links = links,
            page = new { number = page, size, totalItems, totalPages },
            _embedded = new Dictionary<string, object> { [name] = items }
        };
    }
}
