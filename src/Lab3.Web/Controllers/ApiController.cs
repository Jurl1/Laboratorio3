using Lab3.Web.Data;
using Lab3.Web.Infrastructure;
using Lab3.Web.Models;
using Lab3.Web.Services;
using Lab3.Web.Services.Catalog;
using Lab3.Web.Services.Tmdb;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Lab3.Web.Controllers;

/// <summary>
/// Endpoints que usa el JS con fetch (likes y bookmarks) sin recargar la página.
/// El anti-forgery token viaja en el header RequestVerificationToken (filtro global).
/// </summary>
[Authorize]
[Route("api")]
public class ApiController(AppDbContext db, ICatalogService catalog, TimeProvider clock, Notifier notifier) : Controller
{
    [HttpPost("reviews/{id:int}/like")]
    public async Task<IActionResult> ToggleLike(int id, CancellationToken ct)
    {
        var me = User.UserId()!;
        var review = await db.Reviews.Where(r => r.Id == id).Select(r => new { r.Id, r.UserId }).FirstOrDefaultAsync(ct);
        if (review is null) return NotFound();
        if (review.UserId == me) return BadRequest(new { error = "No podés darle like a tu propia review." });

        var like = await db.ReviewLikes.FindAsync([me, id], ct);
        if (like is null)
        {
            db.ReviewLikes.Add(new ReviewLike { UserId = me, ReviewId = id });
            await notifier.NotifyAsync(review.UserId, me, NotificationType.Like, id, ct);
        }
        else
            db.ReviewLikes.Remove(like);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Doble click: el like ya existía.
            db.ChangeTracker.Clear();
        }

        var count = await db.ReviewLikes.CountAsync(l => l.ReviewId == id, ct);
        var liked = await db.ReviewLikes.AnyAsync(l => l.ReviewId == id && l.UserId == me, ct);
        return Json(new { liked, count });
    }

    /// <summary>Guarda o cambia el estado. Con status null, saca el título de las listas.</summary>
    [HttpPost("bookmarks")]
    public async Task<IActionResult> SetBookmark([FromBody] BookmarkRequest req, CancellationToken ct)
    {
        if (Display.ParseSlug(req.Tipo) is not { } type) return BadRequest(new { error = "Tipo inválido." });
        if (req.Status is { } s && !Enum.IsDefined(s)) return BadRequest(new { error = "Estado inválido." });

        Title? title;
        try
        {
            title = await catalog.EnsureTitleAsync(type, req.TmdbId, ct);
        }
        catch (CatalogUnavailableException)
        {
            title = await db.Titles.FirstOrDefaultAsync(t => t.TmdbType == type && t.TmdbId == req.TmdbId, ct);
        }
        if (title is null) return NotFound();

        var me = User.UserId()!;
        var bookmark = await db.Bookmarks.FindAsync([me, title.Id], ct);

        if (req.Status is null)
        {
            if (bookmark is not null) db.Bookmarks.Remove(bookmark);
        }
        else if (bookmark is null)
        {
            db.Bookmarks.Add(new Bookmark { UserId = me, TitleId = title.Id, Status = req.Status.Value, CreatedAt = DateTime.UtcNow });
        }
        else
        {
            bookmark.Status = req.Status.Value;
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            return Conflict(new { error = "Probá de nuevo." });
        }

        return Json(new { status = req.Status?.ToString() });
    }

    /// <summary>
    /// Puntuar con un click, sin escribir (como IMDb). Con puntaje null se quita, salvo que la review tenga texto.
    /// Sirve para títulos y, con temporada y episodio, para episodios.
    /// </summary>
    [HttpPost("puntaje")]
    public async Task<IActionResult> SetRating([FromBody] RatingRequest req, CancellationToken ct)
    {
        if (Display.ParseSlug(req.Tipo) is not { } type) return BadRequest(new { error = "Tipo inválido." });
        if (req.Puntaje is { } p && p is < 1 or > 10) return BadRequest(new { error = "El puntaje va de 1 a 10." });
        var isEpisode = req.Temporada is not null && req.Episodio is not null;
        if (isEpisode && type != TmdbType.Tv) return BadRequest(new { error = "Solo las series tienen episodios." });

        var today = Display.Today(clock);
        Title? title;
        Episode? episode = null;
        try
        {
            if (isEpisode)
            {
                var series = await catalog.GetDetailAsync(TmdbType.Tv, req.TmdbId, ct);
                if (series is null) return NotFound();
                var season = await catalog.GetSeasonAsync(req.TmdbId, req.Temporada!.Value, series.OriginalLanguage, ct);
                var ep = season?.Episodes.FirstOrDefault(e => e.Number == req.Episodio);
                if (ep is null) return NotFound();
                if (!Release.IsReleased(ep.AirDate, today)) return BadRequest(new { error = "El episodio todavía no se emitió." });
                title = await catalog.SyncTitleAsync(series, ct);
                episode = await catalog.SyncEpisodeAsync(title, ep, ct);
            }
            else
            {
                title = await catalog.EnsureTitleAsync(type, req.TmdbId, ct);
                if (title is null) return NotFound();
                if (!title.IsReleased(today)) return BadRequest(new { error = "Todavía no se estrenó." });
            }
        }
        catch (CatalogUnavailableException)
        {
            return StatusCode(503, new { error = "El catálogo no responde. Probá de nuevo en un rato." });
        }

        var me = User.UserId()!;
        var scope = db.Reviews.Where(r => r.TitleId == title.Id && (episode == null ? r.EpisodeId == null : r.EpisodeId == episode.Id));
        var existing = await db.Reviews.IgnoreQueryFilters().FirstOrDefaultAsync(r => r.UserId == me
            && r.TitleId == title.Id && (episode == null ? r.EpisodeId == null : r.EpisodeId == episode.Id), ct);
        var now = DateTime.UtcNow;

        if (req.Puntaje is null)
        {
            if (existing is not null && existing.Body != "")
                return BadRequest(new { error = "Tu review tiene texto: para quitar el puntaje, borrá la review." });
            if (existing is not null) db.Reviews.Remove(existing);
        }
        else if (existing is null)
        {
            db.Reviews.Add(new Review
            {
                UserId = me,
                TitleId = title.Id,
                EpisodeId = episode?.Id,
                Rating = req.Puntaje.Value,
                Body = "",
                CreatedAt = now,
                UpdatedAt = now,
            });
        }
        else
        {
            existing.Rating = req.Puntaje.Value;
            existing.UpdatedAt = now;
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            return Conflict(new { error = "Probá de nuevo." });
        }

        var summary = await ReviewStats.SummaryAsync(scope, ct);
        return Json(new { puntaje = req.Puntaje, promedio = summary.Average, votos = summary.Count });
    }
}
