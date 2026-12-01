using Lab3.Web.Data;
using Lab3.Web.Infrastructure;
using Lab3.Web.Models;
using Lab3.Web.Services;
using Lab3.Web.Services.Catalog;
using Lab3.Web.Services.Tmdb;
using Lab3.Web.Services.YouTube;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Lab3.Web.Controllers;

[Route("titulo/{tipo}/{id:int}")]
public class TitlesController(
    ICatalogService catalog,
    AppDbContext db,
    IYouTubeClient youtube,
    ApiCache cache,
    TimeProvider clock,
    ILogger<TitlesController> logger) : Controller
{
    // ---------- Detalle ----------

    [HttpGet("")]
    public async Task<IActionResult> Details(string tipo, int id, string? orden, bool sinSpoilers = false, int rpagina = 1, CancellationToken ct = default)
    {
        if (Display.ParseSlug(tipo) is not { } type) return NotFound();

        TitleDetail? detail;
        try
        {
            detail = await catalog.GetDetailAsync(type, id, ct);
        }
        catch (CatalogUnavailableException ex)
        {
            ViewData["CatalogError"] = ex.Message;
            return View("CatalogUnavailable");
        }
        if (detail is null) return NotFound();

        var title = await catalog.SyncTitleAsync(detail, ct);
        var me = User.UserId();

        var all = db.Reviews.Where(r => r.TitleId == title.Id && r.EpisodeId == null);

        // Puntaje de la comunidad: AVG(Rating) sobre todos los puntajes, con o sin texto (PLAN.md §5).
        var summary = await ReviewStats.SummaryAsync(all, ct);

        // Reviews con texto: ordenadas, filtrables y paginadas de a 20 (PLAN-2 fase 11).
        orden = ReviewStats.NormalizeSort(orden);
        var listed = all.WithText();
        if (sinSpoilers) listed = listed.Where(r => !r.HasSpoilers);
        var textCount = await listed.CountAsync(ct);
        var pages = Math.Max(1, (int)Math.Ceiling(textCount / (double)ReviewPageSize));
        rpagina = Math.Clamp(rpagina, 1, pages);
        var reviews = await listed.Sorted(orden)
            .Skip((rpagina - 1) * ReviewPageSize).Take(ReviewPageSize)
            .ToItems(me)
            .ToListAsync(ct);

        // Mi review o puntaje (puede no estar en la página actual o no tener texto).
        var mine = me is null ? null : await all.Where(r => r.UserId == me).ToItems(me).FirstOrDefaultAsync(ct);

        BookmarkStatus? bookmark = null;
        List<(int Id, string Name)> myLists = [];
        if (me is not null)
        {
            myLists = (await db.UserLists.Where(l => l.UserId == me).OrderByDescending(l => l.UpdatedAt)
                    .Select(l => new { l.Id, l.Name }).Take(50).ToListAsync(ct))
                .Select(l => (l.Id, l.Name)).ToList();
            bookmark = await db.Bookmarks
                .Where(b => b.UserId == me && b.TitleId == title.Id)
                .Select(b => (BookmarkStatus?)b.Status)
                .FirstOrDefaultAsync(ct);
        }

        return View(new TitleViewModel
        {
            Detail = detail,
            TitleId = title.Id,
            CommunityAverage = summary.Average,
            CommunityCount = summary.Count,
            Summary = summary,
            Reviews = reviews,
            ReviewCount = textCount,
            ReviewSort = orden,
            HideSpoilers = sinSpoilers,
            ReviewPage = rpagina,
            ReviewPages = pages,
            MyReview = mine,
            MyBookmark = bookmark,
            MyLists = myLists,
            WatchedBySeason = me is null || type != TmdbType.Tv ? [] : await db.EpisodeWatches
                .Where(w => w.UserId == me && w.Episode.TitleId == title.Id)
                .GroupBy(w => w.Episode.SeasonNumber)
                .Select(g => new { Season = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Season, x => x.Count, ct),
            YouTubeEnabled = youtube.IsConfigured,
            IsReleased = Release.IsReleased(detail.ReleaseDate, Display.Today(clock)),
            IsFavorite = me is not null && await db.FavoriteTitles.AnyAsync(f => f.UserId == me && f.TitleId == title.Id, ct),
        });
    }

    private const int ReviewPageSize = 20;

    // ---------- Review: crear / editar / borrar ----------

    [Authorize]
    [HttpGet("review")]
    public async Task<IActionResult> Review(string tipo, int id, CancellationToken ct)
    {
        if (Display.ParseSlug(tipo) is not { } type) return NotFound();
        var title = await EnsureTitle(type, id, ct);
        if (title is null) return NotFound();
        if (NotReleased(title) is { } blocked) return blocked;

        var me = User.UserId()!;
        var existing = await db.Reviews.IgnoreQueryFilters().FirstOrDefaultAsync(r => r.UserId == me && r.TitleId == title.Id && r.EpisodeId == null, ct);

        var model = FormFor(title);
        if (existing is not null)
        {
            model.IsEdit = true;
            model.Rating = existing.Rating;
            model.Body = existing.Body;
            model.HasSpoilers = existing.HasSpoilers;
        }
        return View(model);
    }

    [Authorize]
    [HttpPost("review")]
    public async Task<IActionResult> Review(string tipo, int id, ReviewFormViewModel input, CancellationToken ct)
    {
        if (Display.ParseSlug(tipo) is not { } type) return NotFound();
        var title = await EnsureTitle(type, id, ct);
        if (title is null) return NotFound();
        if (NotReleased(title) is { } blocked) return blocked;

        var me = User.UserId()!;
        var existing = await db.Reviews.IgnoreQueryFilters().FirstOrDefaultAsync(r => r.UserId == me && r.TitleId == title.Id && r.EpisodeId == null, ct);

        ReviewRules.ValidateBody(input, ModelState);
        if (!ModelState.IsValid)
        {
            var model = FormFor(title);
            model.IsEdit = existing is not null;
            model.Rating = input.Rating;
            model.Body = input.Body;
            model.HasSpoilers = input.HasSpoilers;
            return View(model);
        }

        var now = DateTime.UtcNow;
        if (existing is null)
        {
            // Una review por usuario por título (índice único).
            db.Reviews.Add(new Review
            {
                UserId = me,
                TitleId = title.Id,
                Rating = input.Rating!.Value,
                Body = input.Body?.Trim() ?? "",
                HasSpoilers = input.HasSpoilers,
                CreatedAt = now,
                UpdatedAt = now,
            });
            TempData["Flash"] = string.IsNullOrWhiteSpace(input.Body) ? "¡Puntaje guardado!" : "¡Review publicada!";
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
        return Redirect(Display.TitleUrl(type, id) + "#reviews");
    }

    [Authorize]
    [HttpPost("review/borrar")]
    public async Task<IActionResult> DeleteReview(string tipo, int id, CancellationToken ct)
    {
        if (Display.ParseSlug(tipo) is not { } type) return NotFound();
        var me = User.UserId()!;

        var review = await db.Reviews.IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.UserId == me && r.EpisodeId == null && r.Title.TmdbType == type && r.Title.TmdbId == id, ct);
        if (review is not null)
        {
            db.Reviews.Remove(review);
            await db.SaveChangesAsync(ct);
            TempData["Flash"] = "Review borrada.";
        }
        return Redirect(Display.TitleUrl(type, id) + "#reviews");
    }

    // ---------- Pestaña "Videos" (YouTube Data API) ----------

    /// <summary>
    /// Se pide con fetch solo cuando el usuario abre la pestaña. search.list cuesta ~100 unidades de
    /// las 10.000 diarias, así que se cachea 7 días por título (PLAN.md §6).
    /// </summary>
    [HttpGet("videos")]
    public async Task<IActionResult> Videos(string tipo, int id, CancellationToken ct)
    {
        if (Display.ParseSlug(tipo) is not { } type) return NotFound();
        var model = new VideosViewModel();

        if (!youtube.IsConfigured)
        {
            model.Error = "Los videos de YouTube no están configurados.";
            return PartialView("_Videos", model);
        }

        var title = await db.Titles.AsNoTracking().FirstOrDefaultAsync(t => t.TmdbType == type && t.TmdbId == id, ct);
        if (title is null) return NotFound();

        try
        {
            var query = $"{title.OriginalName ?? title.Name}{(title.Year is { } y ? $" {y}" : "")} review";
            model.Videos = await cache.GetOrCreateAsync(
                $"yt:search:{TmdbClient.Segment(type)}:{id}",
                TimeSpan.FromDays(7),
                c => youtube.SearchAsync(query, 6, c),
                ct);
        }
        catch (YouTubeUnavailableException ex)
        {
            logger.LogWarning("YouTube no disponible: {Message}", ex.Message);
            model.Error = "No pudimos cargar los videos ahora. Probá más tarde.";
        }

        return PartialView("_Videos", model);
    }

    private async Task<Title?> EnsureTitle(TmdbType type, int id, CancellationToken ct)
    {
        try
        {
            return await catalog.EnsureTitleAsync(type, id, ct);
        }
        catch (CatalogUnavailableException)
        {
            // Si TMDB no responde pero el título ya está en la base, se puede reseñar igual.
            return await db.Titles.FirstOrDefaultAsync(t => t.TmdbType == type && t.TmdbId == id, ct);
        }
    }

    /// <summary>No se reseñan títulos sin estrenar (sin fecha en TMDB o con fecha futura). Borrar sí se puede.</summary>
    private IActionResult? NotReleased(Title title)
    {
        if (title.IsReleased(Display.Today(clock))) return null;

        TempData["FlashError"] = title.ReleaseDate is { } date
            ? $"{title.Name} se estrena el {Display.LongDate(date)}. Vas a poder reseñarlo cuando salga."
            : $"{title.Name} todavía no tiene fecha de estreno. Vas a poder reseñarlo cuando salga.";
        return Redirect(Display.TitleUrl(title.TmdbType, title.TmdbId));
    }

    private static ReviewFormViewModel FormFor(Title title) => new()
    {
        BaseUrl = Display.TitleUrl(title.TmdbType, title.TmdbId),
        Type = title.TmdbType,
        TmdbId = title.TmdbId,
        TitleName = title.Name,
        TitleYear = title.Year,
        TitlePoster = title.PosterPath,
    };
}
