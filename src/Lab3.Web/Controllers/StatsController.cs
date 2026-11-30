using System.Text.Json;
using Lab3.Web.Data;
using Lab3.Web.Infrastructure;
using Lab3.Web.Models;
using Lab3.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Lab3.Web.Controllers;

/// <summary>Estadísticas de un usuario (PLAN-2 fase 16). Todo sale de la base, sin pedir nada a TMDB.</summary>
public class StatsController(AppDbContext db, TimeProvider clock) : Controller
{
    [HttpGet("/usuario/{username}/estadisticas")]
    public async Task<IActionResult> Index(string username, CancellationToken ct)
    {
        var normalized = username.ToUpperInvariant();
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.NormalizedUserName == normalized, ct);
        if (user is null) return NotFound();

        var ratings = db.Reviews.Where(r => r.UserId == user.Id && r.EpisodeId == null);
        var summary = await ReviewStats.SummaryAsync(ratings, ct);

        // "Visto" = lo puntuó, lo marcó como Visto o lo anotó en el diario.
        var watchedIds = await ratings.Select(r => r.TitleId)
            .Union(db.Bookmarks.Where(b => b.UserId == user.Id && b.Status == BookmarkStatus.Visto).Select(b => b.TitleId))
            .Union(db.WatchLogs.Where(w => w.UserId == user.Id).Select(w => w.TitleId))
            .ToListAsync(ct);
        var watched = await db.Titles.AsNoTracking().Where(t => watchedIds.Contains(t.Id))
            .Select(t => new { t.TmdbType, t.IsAnime, t.Year, t.RuntimeMinutes, t.GenresJson })
            .ToListAsync(ct);

        var genres = watched
            .SelectMany(t => ParseGenres(t.GenresJson))
            .GroupBy(g => g)
            .Select(g => new StatBar(g.Key, g.Count()))
            .OrderByDescending(g => g.Count).Take(8).ToList();
        var decades = watched
            .Where(t => t.Year is not null)
            .GroupBy(t => t.Year!.Value / 10 * 10)
            .OrderBy(g => g.Key)
            .Select(g => new StatBar($"{g.Key}s", g.Count()))
            .ToList();

        var year = clock.GetUtcNow().Year;
        var yearStart = new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var topThisYear = await ratings
            .Where(r => r.CreatedAt >= yearStart)
            .OrderByDescending(r => r.Rating).ThenByDescending(r => r.CreatedAt)
            .Take(5)
            .ToItems(User.UserId())
            .ToListAsync(ct);

        return View(new StatsViewModel
        {
            UserName = user.UserName!,
            DisplayName = user.DisplayName,
            Summary = summary,
            WithText = await ratings.CountAsync(r => r.Body != "", ct),
            EpisodeRatings = await db.Reviews.CountAsync(r => r.UserId == user.Id && r.EpisodeId != null, ct),
            Movies = watched.Count(t => t.TmdbType == TmdbType.Movie && !t.IsAnime),
            Series = watched.Count(t => t.TmdbType == TmdbType.Tv && !t.IsAnime),
            Anime = watched.Count(t => t.IsAnime),
            MovieHours = (int)Math.Round(watched.Where(t => t.TmdbType == TmdbType.Movie).Sum(t => t.RuntimeMinutes ?? 0) / 60.0),
            Genres = genres,
            Decades = decades,
            Year = year,
            RatingsThisYear = await ratings.CountAsync(r => r.CreatedAt >= yearStart, ct),
            TopThisYear = topThisYear,
            DiaryThisYear = await db.WatchLogs.CountAsync(w => w.UserId == user.Id && w.WatchedOn >= new DateOnly(year, 1, 1) && w.WatchedOn < new DateOnly(year + 1, 1, 1), ct),
        });
    }

    private static IEnumerable<string> ParseGenres(string json)
    {
        try { return JsonSerializer.Deserialize<List<string>>(json) ?? []; }
        catch (JsonException) { return []; }
    }
}
