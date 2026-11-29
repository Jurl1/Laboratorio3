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

/// <summary>Temporadas y episodios de una serie, con reviews por episodio (como IMDb).</summary>
[Route("titulo/serie/{id:int}/temporada/{season:int}")]
public class EpisodesController(ICatalogService catalog, AppDbContext db, TimeProvider clock) : Controller
{
    // ---------- Lista de episodios de una temporada ----------

    [HttpGet("")]
    public async Task<IActionResult> Season(int id, int season, CancellationToken ct)
    {
        var (series, seasonDetail, error) = await LoadAsync(id, season, ct);
        if (error is not null) return error;

        var me = User.UserId();
        var today = Display.Today(clock);

        // Puntajes de la comunidad por episodio (solo los que tienen reviews existen en la base).
        var stats = await db.Reviews
            .Where(r => r.Episode != null && r.Title.TmdbType == TmdbType.Tv && r.Title.TmdbId == id && r.Episode.SeasonNumber == season)
            .GroupBy(r => r.Episode!.EpisodeNumber)
            .Select(g => new { Number = g.Key, Avg = g.Average(r => r.Rating), Count = g.Count() })
            .ToDictionaryAsync(x => x.Number, ct);

        var mine = me is null
            ? []
            : await db.Reviews
                .Where(r => r.UserId == me && r.Episode != null && r.Title.TmdbType == TmdbType.Tv && r.Title.TmdbId == id && r.Episode.SeasonNumber == season)
                .Select(r => new { r.Episode!.EpisodeNumber, r.Rating })
                .ToDictionaryAsync(x => x.EpisodeNumber, x => x.Rating, ct);

        return View(new SeasonViewModel
        {
            Series = series!,
            Season = seasonDetail!,
            Episodes = seasonDetail!.Episodes.Select(e => new EpisodeRow(
                e,
                stats.TryGetValue(e.Number, out var s) ? Math.Round(s.Avg, 1) : null,
                stats.TryGetValue(e.Number, out var s2) ? s2.Count : 0,
                mine.TryGetValue(e.Number, out var r) ? r : null,
                Release.IsReleased(e.AirDate, today))).ToList(),
        });
    }

    // ---------- Detalle de un episodio ----------

    [HttpGet("episodio/{episode:int}")]
    public async Task<IActionResult> Episode(int id, int season, int episode, CancellationToken ct)
    {
        var (series, seasonDetail, error) = await LoadAsync(id, season, ct);
        if (error is not null) return error;

        var ep = seasonDetail!.Episodes.FirstOrDefault(e => e.Number == episode);
        if (ep is null) return NotFound();

        var me = User.UserId();
        var reviews = await EpisodeReviews(id, season, episode)
            .OrderByDescending(r => r.Likes.Count)
            .ThenByDescending(r => r.CreatedAt)
            .ToItems(me)
            .ToListAsync(ct);

        var index = seasonDetail.Episodes.IndexOf(ep);
        return View(new EpisodeViewModel
        {
            Series = series!,
            Season = seasonDetail,
            Episode = ep,
            Previous = index > 0 ? seasonDetail.Episodes[index - 1] : null,
            Next = index < seasonDetail.Episodes.Count - 1 ? seasonDetail.Episodes[index + 1] : null,
            CommunityAverage = reviews.Count > 0 ? Math.Round(reviews.Average(r => r.Rating), 1) : null,
            CommunityCount = reviews.Count,
            Reviews = reviews,
            MyReview = reviews.FirstOrDefault(r => r.IsMine),
            IsReleased = Release.IsReleased(ep.AirDate, Display.Today(clock)),
        });
    }

    // ---------- Review de un episodio: crear / editar / borrar ----------

    [Authorize]
    [HttpGet("episodio/{episode:int}/review")]
    public async Task<IActionResult> Review(int id, int season, int episode, CancellationToken ct)
    {
        var target = await ReviewTargetAsync(id, season, episode, ct);
        if (target.Error is not null) return target.Error;

        var me = User.UserId()!;
        var existing = await db.Reviews.FirstOrDefaultAsync(r => r.UserId == me && r.EpisodeId == target.Episode!.Id, ct);
        var model = FormFor(target.Title!, target.Summary!);
        if (existing is not null)
        {
            model.IsEdit = true;
            model.Rating = existing.Rating;
            model.Body = existing.Body;
            model.HasSpoilers = existing.HasSpoilers;
        }
        return View("~/Views/Titles/Review.cshtml", model);
    }

    [Authorize]
    [HttpPost("episodio/{episode:int}/review")]
    public async Task<IActionResult> Review(int id, int season, int episode, ReviewFormViewModel input, CancellationToken ct)
    {
        var target = await ReviewTargetAsync(id, season, episode, ct);
        if (target.Error is not null) return target.Error;

        var me = User.UserId()!;
        var existing = await db.Reviews.FirstOrDefaultAsync(r => r.UserId == me && r.EpisodeId == target.Episode!.Id, ct);

        if (!ModelState.IsValid)
        {
            var model = FormFor(target.Title!, target.Summary!);
            model.IsEdit = existing is not null;
            model.Rating = input.Rating;
            model.Body = input.Body;
            model.HasSpoilers = input.HasSpoilers;
            return View("~/Views/Titles/Review.cshtml", model);
        }

        var now = DateTime.UtcNow;
        if (existing is null)
        {
            db.Reviews.Add(new Review
            {
                UserId = me,
                TitleId = target.Title!.Id,
                EpisodeId = target.Episode!.Id,
                Rating = input.Rating!.Value,
                Body = input.Body.Trim(),
                HasSpoilers = input.HasSpoilers,
                CreatedAt = now,
                UpdatedAt = now,
            });
            TempData["Flash"] = "¡Review del episodio publicada!";
        }
        else
        {
            existing.Rating = input.Rating!.Value;
            existing.Body = input.Body.Trim();
            existing.HasSpoilers = input.HasSpoilers;
            existing.UpdatedAt = now;
            TempData["Flash"] = "Review actualizada.";
        }

        await db.SaveChangesAsync(ct);
        return Redirect(Display.EpisodeUrl(id, season, episode) + "#reviews");
    }

    [Authorize]
    [HttpPost("episodio/{episode:int}/review/borrar")]
    public async Task<IActionResult> DeleteReview(int id, int season, int episode, CancellationToken ct)
    {
        var me = User.UserId()!;
        var review = await EpisodeReviews(id, season, episode).FirstOrDefaultAsync(r => r.UserId == me, ct);
        if (review is not null)
        {
            db.Reviews.Remove(review);
            await db.SaveChangesAsync(ct);
            TempData["Flash"] = "Review borrada.";
        }
        return Redirect(Display.EpisodeUrl(id, season, episode) + "#reviews");
    }

    // ---------- Helpers ----------

    private IQueryable<Review> EpisodeReviews(int id, int season, int episode) =>
        db.Reviews.Where(r => r.Episode != null
            && r.Title.TmdbType == TmdbType.Tv && r.Title.TmdbId == id
            && r.Episode.SeasonNumber == season && r.Episode.EpisodeNumber == episode);

    /// <summary>Serie + temporada desde TMDB (cacheadas). Devuelve el error a mostrar si algo falta.</summary>
    private async Task<(TitleDetail? Series, SeasonDetail? Season, IActionResult? Error)> LoadAsync(int id, int season, CancellationToken ct)
    {
        try
        {
            var series = await catalog.GetDetailAsync(TmdbType.Tv, id, ct);
            if (series is null) return (null, null, NotFound());
            var detail = await catalog.GetSeasonAsync(id, season, ct);
            if (detail is null) return (null, null, NotFound());
            return (series, detail, null);
        }
        catch (CatalogUnavailableException ex)
        {
            ViewData["CatalogError"] = ex.Message;
            return (null, null, View("~/Views/Titles/CatalogUnavailable.cshtml"));
        }
    }

    private sealed record Target(Title? Title, Episode? Episode, EpisodeSummary? Summary, IActionResult? Error);

    /// <summary>Serie y episodio listos para reseñar: existen, ya se emitieron y están en la base.</summary>
    private async Task<Target> ReviewTargetAsync(int id, int season, int episode, CancellationToken ct)
    {
        var (series, seasonDetail, error) = await LoadAsync(id, season, ct);
        if (error is not null) return new(null, null, null, error);

        var ep = seasonDetail!.Episodes.FirstOrDefault(e => e.Number == episode);
        if (ep is null) return new(null, null, null, NotFound());

        var url = Display.EpisodeUrl(id, season, episode);
        if (!Release.IsReleased(ep.AirDate, Display.Today(clock)))
        {
            TempData["FlashError"] = ep.AirDate is { } date
                ? $"Este episodio se emite el {Display.LongDate(date)}. Vas a poder reseñarlo cuando salga."
                : "Este episodio todavía no tiene fecha de emisión. Vas a poder reseñarlo cuando salga.";
            return new(null, null, null, Redirect(url));
        }

        var title = await catalog.SyncTitleAsync(series!, ct);
        var row = await catalog.SyncEpisodeAsync(title, ep, ct);
        return new(title, row, ep, null);
    }

    private static ReviewFormViewModel FormFor(Title title, EpisodeSummary ep) => new()
    {
        Type = TmdbType.Tv,
        TmdbId = title.TmdbId,
        TitleName = title.Name,
        TitleYear = title.Year,
        TitlePoster = title.PosterPath,
        BaseUrl = Display.EpisodeUrl(title.TmdbId, ep.Season, ep.Number),
        EpisodeLabel = $"{Display.EpisodeCode(ep.Season, ep.Number)} · {ep.Name}",
    };
}
