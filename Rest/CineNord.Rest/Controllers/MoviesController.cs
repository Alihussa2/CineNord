using System.ComponentModel.DataAnnotations;
using CineNord.Rest.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using CineNord.Rest.Dtos;
using CineNord.Rest.Models;
using CineNord.Rest.Services;

namespace CineNord.Rest.Controllers;

[ApiController]
[Route("v1/movies")]
public class MoviesController(RestDbContext db) : ControllerBase
{
    // GET /v1/movies?s=dune&genre=sci-fi&page=1&size=10
    [HttpGet]
    public async Task<IActionResult> GetMovies(
        [FromQuery] string? s,
        [FromQuery, RegularExpression(MovieRequest.GenrePattern, ErrorMessage = MovieRequest.GenreError)] string? genre,
        [FromQuery, Range(1, 100000)] int page = 1,
        [FromQuery, Range(1, 100)] int size = 10)
    {
        // 1. Byg forespørgslen (EF Core laver parametre, så ingen SQL-injection)
        var query = db.Movies.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(s))
            query = query.Where(m => EF.Functions.ILike(m.Title, $"%{s}%"));

        if (!string.IsNullOrWhiteSpace(genre))
            query = query.Where(m => m.Genre == genre);

        // 2. Tæl og hent den ønskede side
        var totalItems = await query.CountAsync();

        var movies = await query
            .OrderBy(m => m.Id)
            .Skip((page - 1) * size)
            .Take(size)
            .ToListAsync();

        // 3. Svar med links til de andre sider
        return Ok(Paging.Create("/v1/movies", "movies", movies.Select(ToDto), page, size, totalItems,
            new() { ["s"] = s, ["genre"] = genre }));
    }

    // GET /v1/movies/5
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetMovie(int id)
    {
        var movie = await db.Movies.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id);

        if (movie is null)
            return NotFound(new { error = $"Film med id {id} findes ikke" });

        return Ok(ToDto(movie));
    }

    // POST /v1/movies
    [HttpPost]
    [Authorize(Roles = "admin")]
    public async Task<IActionResult> CreateMovie(MovieRequest request)
    {
        var movie = new Movie();
        Apply(movie, request);

        db.Movies.Add(movie);
        await db.SaveChangesAsync();

        // 201 Created + Location-header der peger på den nye film
        return CreatedAtAction(nameof(GetMovie), new { id = movie.Id }, ToDto(movie));
    }

    // PUT /v1/movies/5
    [HttpPut("{id:int}")]
    [Authorize(Roles = "admin")]
    public async Task<IActionResult> UpdateMovie(int id, MovieRequest request)
    {
        var movie = await db.Movies.FindAsync(id);
        if (movie is null)
            return NotFound(new { error = $"Film med id {id} findes ikke" });

        Apply(movie, request);
        await db.SaveChangesAsync();

        return Ok(ToDto(movie));
    }

    // DELETE /v1/movies/5
    [HttpDelete("{id:int}")]
    [Authorize(Roles = "admin")]
    public async Task<IActionResult> DeleteMovie(int id)
    {
        var movie = await db.Movies.FindAsync(id);
        if (movie is null)
            return NotFound(new { error = $"Film med id {id} findes ikke" });

        if (await db.Screenings.AnyAsync(sc => sc.MovieId == id))
            return Conflict(new { error = "Filmen har forestillinger og kan ikke slettes" });

        db.Movies.Remove(movie);
        await db.SaveChangesAsync();

        return NoContent();
    }

    // Kopierer de tilladte felter fra request til entitet
    private static void Apply(Movie movie, MovieRequest r)
    {
        movie.Title = r.Title.Trim();
        movie.Genre = r.Genre;
        movie.DurationMinutes = r.DurationMinutes;
        movie.AgeRating = r.AgeRating;
        movie.ReleaseYear = r.ReleaseYear;
    }

    // Samme svarformat for en film overalt
    private object ToDto(Movie m) => new
    {
        m.Id,
        m.Title,
        m.Genre,
        m.DurationMinutes,
        m.AgeRating,
        m.ReleaseYear,
        _links = MovieLinks(m.Id)
    };

    // Kontekstuelle links til én film
    private Dictionary<string, object> MovieLinks(int id)
    {
        var links = new Dictionary<string, object>
        {
            ["self"] = new { href = $"/v1/movies/{id}" },
            ["screenings"] = new { href = $"/v1/screenings?movie_id={id}" }
        };

        // update og delete vises kun for admin, fordi kun admin må bruge dem
        if (User.IsInRole("admin"))
        {
            links["update"] = new { href = $"/v1/movies/{id}", method = "PUT" };
            links["delete"] = new { href = $"/v1/movies/{id}", method = "DELETE" };
        }

        return links;
    }
}
