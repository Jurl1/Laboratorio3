using Lab3.Web.Data;
using Lab3.Web.Infrastructure;
using Lab3.Web.Models;
using Lab3.Web.Services.Catalog;
using Lab3.Web.Services.Tmdb;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Lab3.Web.Controllers;

/// <summary>
/// Marcar episodios como vistos con un click (el ✓ de Jellyfin), uno por uno o la temporada entera.
/// Lo usa el JS con fetch; el anti-forgery token va en el header.
/// </summary>
[Authorize]
[Route("api/visto")]
public class WatchController(AppDbContext db, ICatalogService catalog, TimeProvider clock) : Controller
{
    /// <summary>Con Episodio: ese episodio. Sin Episodio: todos los ya emitidos de la temporada.</summary>
    [HttpPost("")]
    public async Task<IActionResult> Set([FromBody] WatchRequest req, CancellationToken ct)
    {
        TitleDetail? series;
        SeasonDetail? season;
        try
        {
            series = await catalog.GetDetailAsync(TmdbType.Tv, req.TmdbId, ct);
            if (series is null) return NotFound();
            season = await catalog.GetSeasonAsync(req.TmdbId, req.Temporada, series.OriginalLanguage, ct);
            if (season is null) return NotFound();
        }
        catch (CatalogUnavailableException)
        {
            return StatusCode(503, new { error = "El catálogo no responde. Probá de nuevo en un rato." });
        }

        var today = Display.Today(clock);
        var released = season.Episodes.Where(e => Release.IsReleased(e.AirDate, today)).ToList();
        List<EpisodeSummary> targets;
        if (req.Episodio is { } number)
        {
            var ep = season.Episodes.FirstOrDefault(e => e.Number == number);
            if (ep is null) return NotFound();
            if (!Release.IsReleased(ep.AirDate, today)) return BadRequest(new { error = "El episodio todavía no se emitió." });
            targets = [ep];
        }
        else
        {
            targets = released;
        }

        var me = User.UserId()!;
        var title = await catalog.SyncTitleAsync(series, ct);
        var rows = await catalog.EnsureEpisodesAsync(title, targets, ct);
        var ids = rows.Values.Select(e => e.Id).ToList();
        var already = await db.EpisodeWatches.Where(w => w.UserId == me && ids.Contains(w.EpisodeId)).ToListAsync(ct);

        if (req.Visto)
        {
            var have = already.Select(w => w.EpisodeId).ToHashSet();
            var now = clock.GetUtcNow().UtcDateTime;
            db.EpisodeWatches.AddRange(ids.Where(id => !have.Contains(id)).Select(id => new EpisodeWatch { UserId = me, EpisodeId = id, WatchedAt = now }));

            // Ver un episodio pone la serie en "Viendo" (si no estaba en la watchlist o estaba "Pendiente").
            var bookmark = await db.Bookmarks.FindAsync([me, title.Id], ct);
            if (bookmark is null)
                db.Bookmarks.Add(new Bookmark { UserId = me, TitleId = title.Id, Status = BookmarkStatus.Viendo, CreatedAt = now });
            else if (bookmark.Status == BookmarkStatus.Pendiente)
                bookmark.Status = BookmarkStatus.Viendo;
        }
        else
        {
            db.EpisodeWatches.RemoveRange(already);
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear(); // doble click: ya estaba marcado
        }

        var watched = await db.EpisodeWatches.CountAsync(w => w.UserId == me && w.Episode.TitleId == title.Id && w.Episode.SeasonNumber == req.Temporada, ct);
        return Json(new { visto = req.Visto, vistos = watched, total = released.Count });
    }
}
