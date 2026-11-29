using Lab3.Web.Data;
using Lab3.Web.Infrastructure;
using Lab3.Web.Models;
using Lab3.Web.Services.Catalog;
using Lab3.Web.Services.Tmdb;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Lab3.Web.Controllers;

/// <summary>Sagas y galería de imágenes (PLAN-2 fase 13).</summary>
public class CollectionsController(ICatalogService catalog, AppDbContext db) : Controller
{
    /// <summary>Saga: todas las películas en orden y cuántas viste.</summary>
    [HttpGet("/coleccion/{id:int}")]
    public async Task<IActionResult> Collection(int id, CancellationToken ct)
    {
        CollectionDetail? col;
        try
        {
            col = await catalog.GetCollectionAsync(id, ct);
        }
        catch (CatalogUnavailableException ex)
        {
            ViewData["CatalogError"] = ex.Message;
            return View("~/Views/Titles/CatalogUnavailable.cshtml");
        }
        if (col is null) return NotFound();

        // "Vista" = la puntuaste o la marcaste como Visto.
        var seen = new HashSet<int>();
        if (User.UserId() is { } me)
        {
            var ids = col.Parts.Select(p => p.TmdbId).ToList();
            var rated = await db.Reviews
                .Where(r => r.UserId == me && r.EpisodeId == null && r.Title.TmdbType == TmdbType.Movie && ids.Contains(r.Title.TmdbId))
                .Select(r => r.Title.TmdbId).ToListAsync(ct);
            var watched = await db.Bookmarks
                .Where(b => b.UserId == me && b.Status == BookmarkStatus.Visto && b.Title.TmdbType == TmdbType.Movie && ids.Contains(b.Title.TmdbId))
                .Select(b => b.Title.TmdbId).ToListAsync(ct);
            seen.UnionWith(rated);
            seen.UnionWith(watched);
        }

        return View(new CollectionViewModel { Collection = col, Seen = seen });
    }

    [HttpGet("/titulo/{tipo}/{id:int}/imagenes")]
    public async Task<IActionResult> Gallery(string tipo, int id, CancellationToken ct)
    {
        if (Display.ParseSlug(tipo) is not { } type) return NotFound();
        try
        {
            var detail = await catalog.GetDetailAsync(type, id, ct);
            if (detail is null) return NotFound();
            var gallery = await catalog.GetGalleryAsync(type, id, ct);
            return View(new GalleryViewModel { Detail = detail, Gallery = gallery ?? new Gallery([], []) });
        }
        catch (CatalogUnavailableException ex)
        {
            ViewData["CatalogError"] = ex.Message;
            return View("~/Views/Titles/CatalogUnavailable.cshtml");
        }
    }
}
