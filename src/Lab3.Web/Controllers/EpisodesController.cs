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
    private const int PageSize = 50;

    // ---------- Lista de episodios de una temporada (paginada, con búsqueda) ----------

    [HttpGet("")]
    public async Task<IActionResult> Season(int id, int season, string? q, int pagina = 1, CancellationToken ct = default)
    {
        var (series, seasonDetail, error) = await LoadAsync(id, season, ct);
        if (error is not null) return error;

        // Buscar por número salta directo al episodio.
        q = (q ?? "").Trim();
        if (q.Length > 100) q = q[..100];
        if (int.TryParse(q, out var number) && seasonDetail!.Episodes.Any(e => e.Number == number))
            return Redirect(Display.EpisodeUrl(id, season, number));

        var matches = q.Length == 0
            ? seasonDetail!.Episodes
            : seasonDetail!.Episodes.Where(e => Matches(e, q)).ToList();

        List<EpisodeGroupInfo> groups = [];
        try { groups = await catalog.GetEpisodeGroupsAsync(id, ct); }
        catch (CatalogUnavailableException) { }

        var baseUrl = Display.SeasonUrl(id, season) + (q.Length > 0 ? $"?q={Uri.EscapeDataString(q)}" : "");
        var today = Display.Today(clock);
        var me = User.UserId();
        return View(new SeasonViewModel
        {
            Series = series!,
            Season = seasonDetail,
            ReleasedCount = seasonDetail.Episodes.Count(e => Release.IsReleased(e.AirDate, today)),
            WatchedCount = me is null ? 0 : await db.EpisodeWatches.CountAsync(w => w.UserId == me
                && w.Episode.Title.TmdbType == TmdbType.Tv && w.Episode.Title.TmdbId == id && w.Episode.SeasonNumber == season, ct),
            Groups = groups,
            List = await ListAsync(series!, matches, seasonDetail.PosterPath, pagina, q, baseUrl, ct),
        });
    }

    // ---------- Orden alternativo de TMDB (episode group: por año, arcos, DVD…) ----------

    [HttpGet("~/titulo/serie/{id:int}/grupo/{groupId}")]
    public async Task<IActionResult> Group(int id, string groupId, int parte = 1, int pagina = 1, CancellationToken ct = default)
    {
        TitleDetail? series;
        EpisodeGroupDetail? group;
        List<EpisodeGroupInfo> groups;
        try
        {
            series = await catalog.GetDetailAsync(TmdbType.Tv, id, ct);
            if (series is null) return NotFound();
            groups = await catalog.GetEpisodeGroupsAsync(id, ct);
            // Solo grupos de esta serie.
            if (groups.All(g => g.Id != groupId)) return NotFound();
            group = await catalog.GetEpisodeGroupAsync(groupId, series.OriginalLanguage, ct);
        }
        catch (CatalogUnavailableException ex)
        {
            ViewData["CatalogError"] = ex.Message;
            return View("~/Views/Titles/CatalogUnavailable.cshtml");
        }
        if (group is null || group.Parts.Count == 0) return NotFound();

        var index = Math.Clamp(parte, 1, group.Parts.Count) - 1;
        var part = group.Parts[index];
        var baseUrl = $"/titulo/serie/{id}/grupo/{groupId}?parte={index + 1}";
        return View(new EpisodeGroupViewModel
        {
            Series = series,
            Group = group,
            Part = part,
            PartIndex = index,
            Groups = groups,
            List = await ListAsync(series, part.Episodes, null, pagina, "", baseUrl, ct),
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
        var summary = await ReviewStats.SummaryAsync(EpisodeReviews(id, season, episode), ct);
        var reviews = await EpisodeReviews(id, season, episode).WithText()
            .Sorted("utiles")
            .Take(100)
            .ToItems(me)
            .ToListAsync(ct);
        var mine = me is null ? null : await EpisodeReviews(id, season, episode).Where(r => r.UserId == me).ToItems(me).FirstOrDefaultAsync(ct);

        // Director, guion e invitados: si TMDB falla, la página sale igual sin esa parte.
        EpisodeCredits? credits = null;
        try { credits = await catalog.GetEpisodeCreditsAsync(id, season, episode, ct); }
        catch (CatalogUnavailableException) { }

        var index = seasonDetail.Episodes.IndexOf(ep);
        return View(new EpisodeViewModel
        {
            Series = series!,
            Season = seasonDetail,
            Episode = ep,
            Previous = index > 0 ? seasonDetail.Episodes[index - 1] : null,
            Next = index < seasonDetail.Episodes.Count - 1 ? seasonDetail.Episodes[index + 1] : null,
            Credits = credits,
            Watched = me is not null && await db.EpisodeWatches.AnyAsync(w => w.UserId == me
                && w.Episode.Title.TmdbType == TmdbType.Tv && w.Episode.Title.TmdbId == id
                && w.Episode.SeasonNumber == season && w.Episode.EpisodeNumber == episode, ct),
            CommunityAverage = summary.Average,
            CommunityCount = summary.Count,
            Summary = summary,
            Reviews = reviews,
            MyReview = mine,
            IsReleased = Release.IsReleased(ep.AirDate, Display.Today(clock)),
        });
    }

    /// <summary>Página de episodios con los puntajes de la comunidad y los míos (una consulta para cada uno).</summary>
    private async Task<EpisodeListViewModel> ListAsync(
        TitleDetail series, List<EpisodeSummary> episodes, string? seasonPoster, int page, string query, string baseUrl, CancellationToken ct)
    {
        var totalPages = Math.Max(1, (int)Math.Ceiling(episodes.Count / (double)PageSize));
        page = Math.Clamp(page, 1, totalPages);
        var slice = episodes.Skip((page - 1) * PageSize).Take(PageSize).ToList();

        var id = series.TmdbId;
        var seasons = slice.Select(e => e.Season).Distinct().ToList();
        var reviews = db.Reviews.Where(r => r.Episode != null
            && r.Title.TmdbType == TmdbType.Tv && r.Title.TmdbId == id
            && seasons.Contains(r.Episode.SeasonNumber));

        var stats = (await reviews
                .GroupBy(r => new { r.Episode!.SeasonNumber, r.Episode.EpisodeNumber })
                .Select(g => new { g.Key.SeasonNumber, g.Key.EpisodeNumber, Avg = g.Average(r => r.Rating), Count = g.Count() })
                .ToListAsync(ct))
            .ToDictionary(x => (x.SeasonNumber, x.EpisodeNumber));

        var me = User.UserId();
        var mine = me is null
            ? []
            : (await reviews.Where(r => r.UserId == me)
                .Select(r => new { r.Episode!.SeasonNumber, r.Episode.EpisodeNumber, r.Rating })
                .ToListAsync(ct))
              .ToDictionary(x => (x.SeasonNumber, x.EpisodeNumber), x => x.Rating);

        var watched = me is null
            ? []
            : (await db.EpisodeWatches
                .Where(w => w.UserId == me && w.Episode.Title.TmdbType == TmdbType.Tv && w.Episode.Title.TmdbId == id
                            && seasons.Contains(w.Episode.SeasonNumber))
                .Select(w => new { w.Episode.SeasonNumber, w.Episode.EpisodeNumber })
                .ToListAsync(ct))
              .Select(w => (w.SeasonNumber, w.EpisodeNumber)).ToHashSet();

        var today = Display.Today(clock);
        return new EpisodeListViewModel
        {
            Series = series,
            SeasonPoster = seasonPoster,
            Page = page,
            TotalPages = totalPages,
            TotalCount = episodes.Count,
            Query = query,
            BaseUrl = baseUrl,
            Rows = slice.Select(e => new EpisodeRow(
                e,
                stats.TryGetValue((e.Season, e.Number), out var s) ? Math.Round(s.Avg, 1) : null,
                stats.TryGetValue((e.Season, e.Number), out var s2) ? s2.Count : 0,
                mine.TryGetValue((e.Season, e.Number), out var r) ? r : null,
                Release.IsReleased(e.AirDate, today),
                watched.Contains((e.Season, e.Number)))).ToList(),
        };
    }

    private static bool Matches(EpisodeSummary e, string q) =>
        e.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase)
        || (e.OriginalName?.Contains(q, StringComparison.CurrentCultureIgnoreCase) ?? false)
        || (e.Overview?.Contains(q, StringComparison.CurrentCultureIgnoreCase) ?? false);

    // ---------- Review de un episodio: crear / editar / borrar ----------

    [Authorize]
    [HttpGet("episodio/{episode:int}/review")]
    public async Task<IActionResult> Review(int id, int season, int episode, CancellationToken ct)
    {
        var target = await ReviewTargetAsync(id, season, episode, ct);
        if (target.Error is not null) return target.Error;

        var me = User.UserId()!;
        var existing = await db.Reviews.IgnoreQueryFilters().FirstOrDefaultAsync(r => r.UserId == me && r.EpisodeId == target.Episode!.Id, ct);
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
        var existing = await db.Reviews.IgnoreQueryFilters().FirstOrDefaultAsync(r => r.UserId == me && r.EpisodeId == target.Episode!.Id, ct);

        ReviewRules.ValidateBody(input, ModelState);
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
                Body = input.Body?.Trim() ?? "",
                HasSpoilers = input.HasSpoilers,
                CreatedAt = now,
                UpdatedAt = now,
            });
            TempData["Flash"] = "¡Review del episodio publicada!";
        }
        else
        {
            existing.Rating = input.Rating!.Value;
            existing.Body = input.Body?.Trim() ?? "";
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
        var review = await db.Reviews.IgnoreQueryFilters().FirstOrDefaultAsync(r => r.UserId == me && r.Episode != null
            && r.Title.TmdbType == TmdbType.Tv && r.Title.TmdbId == id
            && r.Episode.SeasonNumber == season && r.Episode.EpisodeNumber == episode, ct);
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
            var detail = await catalog.GetSeasonAsync(id, season, series.OriginalLanguage, ct);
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
        EpisodeOriginalName = ep.OriginalName,
    };
}
