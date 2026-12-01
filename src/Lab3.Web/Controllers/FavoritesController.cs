using Lab3.Web.Data;
using Lab3.Web.Infrastructure;
using Lab3.Web.Models;
using Lab3.Web.Services;
using Lab3.Web.Services.Catalog;
using Lab3.Web.Services.Tmdb;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Lab3.Web.Controllers;

/// <summary>
/// Favoritos de películas, series y anime (PLAN-3 fase 19). Públicos en el perfil, como las listas.
/// Los botones mandan un formulario normal; el JS lo intercepta y pide JSON para no recargar la página.
/// </summary>
public class FavoritesController(AppDbContext db, ICatalogService catalog, FavoriteNews news) : Controller
{
    /// <summary>Tope por usuario y por tipo (títulos / actores): acota el trabajo de las novedades (fase 21).</summary>
    public const int MaxPerUser = 200;

    [Authorize]
    [HttpPost("/favoritos/titulo/{tipo}/{id:int}")]
    [EnableRateLimiting(RateLimits.Social)]
    public async Task<IActionResult> ToggleTitle(string tipo, int id, CancellationToken ct)
    {
        if (Display.ParseSlug(tipo) is not { } type) return NotFound();
        var back = Display.TitleUrl(type, id);

        Title? title;
        try
        {
            // Detalle + sync (no EnsureTitle): así la saga queda guardada aunque el título ya estuviera en la base.
            var detail = await catalog.GetDetailAsync(type, id, ct);
            if (detail is null) return NotFound();
            title = await catalog.SyncTitleAsync(detail, ct);
        }
        catch (CatalogUnavailableException)
        {
            title = await db.Titles.FirstOrDefaultAsync(t => t.TmdbType == type && t.TmdbId == id, ct);
            if (title is null) return Fail(503, "El catálogo no responde. Probá de nuevo en un rato.", back);
        }

        var me = User.UserId()!;
        var favorite = await db.FavoriteTitles.FindAsync([me, title.Id], ct);
        if (favorite is not null)
        {
            db.FavoriteTitles.Remove(favorite);
        }
        else
        {
            if (await db.FavoriteTitles.CountAsync(f => f.UserId == me, ct) >= MaxPerUser)
                return Fail(400, $"Llegaste al máximo de {MaxPerUser} títulos favoritos.", back);
            db.FavoriteTitles.Add(new FavoriteTitle { UserId = me, TitleId = title.Id, CreatedAt = DateTime.UtcNow });
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear(); // Doble click: ya estaba guardado.
        }

        var isFavorite = await db.FavoriteTitles.AnyAsync(f => f.UserId == me && f.TitleId == title.Id, ct);
        // Fase 21: buscar ya mismo otras entregas de la saga, así aparecen enseguida en la actividad.
        if (isFavorite && title.CollectionId is { } collectionId)
            await news.TryCheckCollectionAsync(collectionId, ct);
        return Done(isFavorite, back, isFavorite ? $"{title.Name} está en tus favoritos." : $"{title.Name} salió de tus favoritos.");
    }

    /// <summary>Actor favorito (PLAN-3 fase 20). La persona se guarda en People la primera vez.</summary>
    [Authorize]
    [HttpPost("/favoritos/persona/{id:int}")]
    [EnableRateLimiting(RateLimits.Social)]
    public async Task<IActionResult> TogglePerson(int id, CancellationToken ct)
    {
        var back = $"/persona/{id}";
        Person? person;
        try
        {
            person = await catalog.EnsurePersonAsync(id, ct);
        }
        catch (CatalogUnavailableException)
        {
            person = await db.People.FirstOrDefaultAsync(p => p.TmdbId == id, ct);
            if (person is null) return Fail(503, "El catálogo no responde. Probá de nuevo en un rato.", back);
        }
        if (person is null) return NotFound();

        var me = User.UserId()!;
        var favorite = await db.FavoritePeople.FindAsync([me, person.Id], ct);
        if (favorite is not null)
        {
            db.FavoritePeople.Remove(favorite);
        }
        else
        {
            if (await db.FavoritePeople.CountAsync(f => f.UserId == me, ct) >= MaxPerUser)
                return Fail(400, $"Llegaste al máximo de {MaxPerUser} actores favoritos.", back);
            db.FavoritePeople.Add(new FavoritePerson { UserId = me, PersonId = person.Id, CreatedAt = DateTime.UtcNow });
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
        }

        var isFavorite = await db.FavoritePeople.AnyAsync(f => f.UserId == me && f.PersonId == person.Id, ct);
        // Fase 21: buscar ya mismo sus películas nuevas.
        if (isFavorite)
            await news.TryCheckPersonAsync(person, ct);
        return Done(isFavorite, back, isFavorite ? $"{person.Name} está en tus favoritos." : $"{person.Name} salió de tus favoritos.");
    }

    /// <summary>Favoritos públicos de un usuario, con pestañas por tipo.</summary>
    [HttpGet("/usuario/{username}/favoritos")]
    public async Task<IActionResult> OfUser(string username, string? ver, CancellationToken ct)
    {
        var normalized = username.ToUpperInvariant();
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.NormalizedUserName == normalized, ct);
        if (user is null) return NotFound();

        var all = db.FavoriteTitles.Where(f => f.UserId == user.Id);
        var counts = new Dictionary<string, int>
        {
            ["peliculas"] = await all.CountAsync(f => f.Title.TmdbType == TmdbType.Movie && !f.Title.IsAnime, ct),
            ["series"] = await all.CountAsync(f => f.Title.TmdbType == TmdbType.Tv && !f.Title.IsAnime, ct),
            ["anime"] = await all.CountAsync(f => f.Title.IsAnime, ct),
            ["actores"] = await db.FavoritePeople.CountAsync(f => f.UserId == user.Id, ct),
        };

        var tab = ver is "peliculas" or "series" or "anime" or "actores" ? ver : counts.FirstOrDefault(c => c.Value > 0).Key ?? "peliculas";
        var filtered = tab switch
        {
            "series" => all.Where(f => f.Title.TmdbType == TmdbType.Tv && !f.Title.IsAnime),
            "anime" => all.Where(f => f.Title.IsAnime),
            _ => all.Where(f => f.Title.TmdbType == TmdbType.Movie && !f.Title.IsAnime),
        };

        return View(new FavoritesViewModel
        {
            UserName = user.UserName!,
            DisplayName = user.DisplayName,
            IsMe = User.UserId() == user.Id,
            Tab = tab,
            Counts = counts,
            Titles = tab == "actores" ? [] : await filtered
                .OrderByDescending(f => f.CreatedAt)
                .Select(f => new TitleCard(f.Title.TmdbType, f.Title.TmdbId, f.Title.Name, f.Title.Year, f.Title.PosterPath, 0, f.Title.IsAnime))
                .ToListAsync(ct),
            People = tab != "actores" ? [] : await db.FavoritePeople
                .Where(f => f.UserId == user.Id)
                .OrderByDescending(f => f.CreatedAt)
                .Select(f => new PersonCard(f.Person.TmdbId, f.Person.Name, f.Person.ProfilePath, f.Person.KnownForDepartment, null))
                .ToListAsync(ct),
        });
    }

    /// <summary>JSON para el fetch; sin JS, mensaje flash y vuelta a la página.</summary>
    private IActionResult Done(bool isFavorite, string back, string message)
    {
        if (WantsJson) return Json(new { favorito = isFavorite, mensaje = message });
        TempData["Flash"] = message;
        return Redirect(back);
    }

    private IActionResult Fail(int status, string error, string back)
    {
        if (WantsJson) return StatusCode(status, new { error });
        TempData["FlashError"] = error;
        return Redirect(back);
    }

    private bool WantsJson => Request.Headers.Accept.ToString().Contains("application/json", StringComparison.OrdinalIgnoreCase);
}
