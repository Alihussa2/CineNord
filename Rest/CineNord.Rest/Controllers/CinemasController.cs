using System.ComponentModel.DataAnnotations;
using CineNord.Rest.Data;
using CineNord.Rest.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CineNord.Rest.Controllers;

[ApiController]
[Route("v1/cinemas")]
public class CinemasController(RestDbContext db) : ControllerBase
{
    // GET /v1/cinemas?s=palads&city=københavn&page=1&size=10
    [HttpGet]
    public async Task<IActionResult> GetCinemas(
        [FromQuery] string? s,
        [FromQuery] string? city,
        [FromQuery, Range(1, 100000)] int page = 1,
        [FromQuery, Range(1, 100)] int size = 10)
    {
        var query = db.Cinemas.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(s))
            query = query.Where(c => EF.Functions.ILike(c.Name, $"%{s}%"));

        if (!string.IsNullOrWhiteSpace(city))
            query = query.Where(c => EF.Functions.ILike(c.City, city));

        var totalItems = await query.CountAsync();

        var cinemas = await query
            .OrderBy(c => c.Id)
            .Skip((page - 1) * size)
            .Take(size)
            .ToListAsync();

        return Ok(Paging.Create("/v1/cinemas", "cinemas", cinemas.Select(c => new
            {
                c.Id,
                c.Name,
                c.City,
                c.Address,
                _links = CinemaLinks(c.Id)
            }), page, size, totalItems,
            new() { ["s"] = s, ["city"] = city }));
    }

    // GET /v1/cinemas/1  (inkl. biografens sale)
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetCinema(int id)
    {
        var cinema = await db.Cinemas
            .AsNoTracking()
            .Include(c => c.Auditoriums)
            .FirstOrDefaultAsync(c => c.Id == id);

        if (cinema is null)
            return NotFound(new { error = $"Biograf med id {id} findes ikke" });

        return Ok(new
        {
            cinema.Id,
            cinema.Name,
            cinema.City,
            cinema.Address,
            auditoriums = cinema.Auditoriums.Select(a => new
            {
                a.Id,
                a.Name,
                a.Rows,
                a.SeatsPerRow,
                capacity = a.Rows * a.SeatsPerRow
            }),
            _links = CinemaLinks(cinema.Id)
        });
    }

    private static Dictionary<string, object> CinemaLinks(int id) => new()
    {
        ["self"] = new { href = $"/v1/cinemas/{id}" },
        ["screenings"] = new { href = $"/v1/screenings?cinema_id={id}" }
    };
}
