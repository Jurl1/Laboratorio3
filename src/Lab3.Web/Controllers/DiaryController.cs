using Lab3.Web.Data;
using Lab3.Web.Infrastructure;
using Lab3.Web.Models;
using Lab3.Web.Services.Catalog;
using Lab3.Web.Services.Tmdb;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Lab3.Web.Controllers;

/// <summary>Diario de lo visto y "Lo que se viene" (PLAN-2 fase 14).</summary>
[Authorize]
public class DiaryController(AppDbContext db, ICatalogService catalog, TimeProvider clock, ILogger<DiaryController> logger) : Controller
{
    [HttpGet("/diario")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var me = User.UserId()!;
        var entries = await db.WatchLogs
            .Where(w => w.UserId == me)
            .OrderByDescending(w => w.WatchedOn).ThenByDescending(w => w.CreatedAt)
            .Take(500)
            .Select(w => new DiaryEntry(w.Id, w.WatchedOn, w.IsRewatch, w.Title.TmdbType, w.Title.TmdbId, w.Title.Name, w.Title.Year, w.Title.PosterPath,
                db.Reviews.Where(r => r.UserId == me && r.TitleId == w.TitleId && r.EpisodeId == null).Select(r => (int?)r.Rating).FirstOrDefault()))
            .ToListAsync(ct);
        return View(entries);
    }

    /// <summary>Registrar que lo vi (desde la página del título). También lo marca como "Visto".</summary>
    [HttpPost("/diario")]
    public async Task<IActionResult> Log(string tipo, int tmdbId, DateOnly? fecha, bool reVisto = false, CancellationToken ct = default)
    {
        if (Display.ParseSlug(tipo) is not { } type) return BadRequest();
        var back = Display.TitleUrl(type, tmdbId);
        var today = Display.Today(clock);
        var when = fecha ?? today;
        if (when > today || when.Year < 1900)
        {
            TempData["FlashError"] = "La fecha no puede ser futura.";
            return Redirect(back);
        }

        Title? title;
        try { title = await catalog.EnsureTitleAsync(type, tmdbId, ct); }
        catch (CatalogUnavailableException) { title = await db.Titles.FirstOrDefaultAsync(t => t.TmdbType == type && t.TmdbId == tmdbId, ct); }
        if (title is null) return NotFound();
        if (!title.IsReleased(today))
        {
            TempData["FlashError"] = "Todavía no se estrenó.";
            return Redirect(back);
        }

        var me = User.UserId()!;
        db.WatchLogs.Add(new WatchLog { UserId = me, TitleId = title.Id, WatchedOn = when, IsRewatch = reVisto });

        var bookmark = await db.Bookmarks.FindAsync([me, title.Id], ct);
        if (bookmark is null)
            db.Bookmarks.Add(new Bookmark { UserId = me, TitleId = title.Id, Status = BookmarkStatus.Visto, CreatedAt = DateTime.UtcNow });
        else if (bookmark.Status != BookmarkStatus.Visto)
            bookmark.Status = BookmarkStatus.Visto;

        await db.SaveChangesAsync(ct);
        TempData["Flash"] = $"Anotado en tu diario: {title.Name}, {Display.LongDate(when)}.";
        return Redirect(back);
    }

    [HttpPost("/diario/{id:int}/borrar")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var me = User.UserId()!;
        var entry = await db.WatchLogs.FirstOrDefaultAsync(w => w.Id == id && w.UserId == me, ct);
        if (entry is not null)
        {
            db.WatchLogs.Remove(entry);
            await db.SaveChangesAsync(ct);
        }
        return Redirect("/diario");
    }

    /// <summary>
    /// Próximos episodios de las series que estás "Viendo" y estrenos de las películas "Pendientes".
    /// Las series se consultan a TMDB (cacheado 24 h), hasta 30 por vez.
    /// </summary>
    [HttpGet("/proximamente")]
    public async Task<IActionResult> Upcoming(CancellationToken ct)
    {
        var me = User.UserId()!;
        var today = Display.Today(clock);
        var items = new List<UpcomingItem>();

        var movies = await db.Bookmarks
            .Where(b => b.UserId == me && b.Status == BookmarkStatus.Pendiente && b.Title.TmdbType == TmdbType.Movie
                        && (b.Title.ReleaseDate == null || b.Title.ReleaseDate > today))
            .Select(b => new { b.Title.TmdbId, b.Title.Name, b.Title.PosterPath, b.Title.ReleaseDate })
            .ToListAsync(ct);
        items.AddRange(movies.Select(m => new UpcomingItem(m.ReleaseDate, TmdbType.Movie, m.TmdbId, m.Name, m.PosterPath, "Estreno", Display.TitleUrl(TmdbType.Movie, m.TmdbId))));

        var series = await db.Bookmarks
            .Where(b => b.UserId == me && b.Title.TmdbType == TmdbType.Tv && (b.Status == BookmarkStatus.Viendo || b.Status == BookmarkStatus.Pendiente))
            .OrderByDescending(b => b.Status == BookmarkStatus.Viendo)
            .Select(b => b.Title.TmdbId)
            .Take(30)
            .ToListAsync(ct);
        var unavailable = false;
        foreach (var id in series)
        {
            try
            {
                var detail = await catalog.GetDetailAsync(TmdbType.Tv, id, ct);
                if (detail?.NextEpisode is { } next)
                    items.Add(new UpcomingItem(next.AirDate, TmdbType.Tv, id, detail.Name, detail.PosterPath,
                        $"{Display.EpisodeCode(next.Season, next.Number)} · {next.Name}", Display.EpisodeUrl(id, next.Season, next.Number)));
            }
            catch (CatalogUnavailableException ex)
            {
                logger.LogInformation("Próximamente sin TMDB: {Message}", ex.Message);
                unavailable = true;
                break;
            }
        }

        ViewData["CatalogError"] = unavailable ? "No pudimos consultar TMDB para todas tus series." : null;
        return View(items
            .OrderBy(i => i.Date is null)
            .ThenBy(i => i.Date)
            .ToList());
    }
}
