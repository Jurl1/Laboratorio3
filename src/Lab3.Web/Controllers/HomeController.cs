using System.Diagnostics;
using Lab3.Web.Data;
using Lab3.Web.Infrastructure;
using Lab3.Web.Models;
using Lab3.Web.Services;
using Lab3.Web.Services.Catalog;
using Lab3.Web.Services.Tmdb;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Lab3.Web.Controllers;

public class HomeController(ICatalogService catalog, AppDbContext db) : Controller
{
    [HttpGet("/")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var model = new HomeViewModel();
        try
        {
            model.Lists = await catalog.GetHomeAsync(ct);
        }
        catch (CatalogUnavailableException ex)
        {
            model.CatalogError = ex.Message;
        }

        if (User.UserId() is { } me)
            await AddPersonalAsync(model, me, ct);

        model.LatestReviews = await db.Reviews
            .Where(r => r.Body != "")
            .OrderByDescending(r => r.CreatedAt)
            .Take(8)
            .ToItems(User.UserId())
            .ToListAsync(ct);

        return View(model);
    }

    /// <summary>
    /// Para el usuario logueado: recomendaciones a partir de su último título con 8 o más,
    /// sin lo que ya puntuó, y las series que está viendo.
    /// </summary>
    private async Task AddPersonalAsync(HomeViewModel model, string me, CancellationToken ct)
    {
        model.ContinueWatching = await db.Bookmarks
            .Where(b => b.UserId == me && b.Status == BookmarkStatus.Viendo)
            .OrderByDescending(b => b.CreatedAt)
            .Take(12)
            .Select(b => new TitleCard(b.Title.TmdbType, b.Title.TmdbId, b.Title.Name, b.Title.Year, b.Title.PosterPath, 0, b.Title.IsAnime))
            .ToListAsync(ct);

        var liked = await db.Reviews
            .Where(r => r.UserId == me && r.EpisodeId == null && r.Rating >= 8)
            .OrderByDescending(r => r.UpdatedAt)
            .Select(r => new { r.Title.TmdbType, r.Title.TmdbId, r.Title.Name, r.Rating })
            .FirstOrDefaultAsync(ct);
        if (liked is null) return;

        try
        {
            var detail = await catalog.GetDetailAsync(liked.TmdbType, liked.TmdbId, ct);
            if (detail is null) return;
            var rated = await db.Reviews.Where(r => r.UserId == me && r.EpisodeId == null)
                .Select(r => new { r.Title.TmdbType, r.Title.TmdbId }).ToListAsync(ct);
            var ratedSet = rated.Select(r => (r.TmdbType, r.TmdbId)).ToHashSet();
            model.ForYou = detail.Similar.Where(s => !ratedSet.Contains((s.Type, s.TmdbId))).Take(12).ToList();
            model.BecauseYouLiked = liked.Name;
            model.BecauseYouLikedRating = liked.Rating;
        }
        catch (CatalogUnavailableException)
        {
            // Sin TMDB, simplemente no se muestra la fila.
        }
    }

    [HttpGet("/acerca")]
    public IActionResult About() => View();
}

[Route("error")]
[IgnoreAntiforgeryToken]
public class ErrorController : Controller
{
    [Route("{code:int}")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Show(int code)
    {
        Response.StatusCode = code is >= 400 and <= 599 ? code : 500;
        ViewData["Code"] = Response.StatusCode;
        ViewData["RequestId"] = Activity.Current?.Id ?? HttpContext.TraceIdentifier;
        return View("~/Views/Shared/Error.cshtml");
    }
}
