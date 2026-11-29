using Lab3.Web.Infrastructure;
using Lab3.Web.Services.Catalog;
using Lab3.Web.Services.Tmdb;
using Microsoft.AspNetCore.Mvc;

namespace Lab3.Web.Controllers;

/// <summary>Autocompletado del buscador y tema claro/oscuro (PLAN-2 fase 18).</summary>
public class UxController(ICatalogService catalog) : Controller
{
    public const string ThemeCookie = "lab3.tema";

    /// <summary>Sugerencias mientras se escribe: hasta 6 títulos y 2 personas (usa la búsqueda cacheada).</summary>
    [HttpGet("/api/sugerencias")]
    [ResponseCache(Duration = 300, Location = ResponseCacheLocation.Client)]
    public async Task<IActionResult> Suggestions(string? q, CancellationToken ct)
    {
        q = (q ?? "").Trim();
        if (q.Length < 2) return Json(Array.Empty<object>());
        if (q.Length > 100) q = q[..100];

        try
        {
            var res = await catalog.SearchAsync(q, 1, ct);
            var titles = res.Items.Take(6).Select(t => new
            {
                label = t.Name,
                sub = $"{Display.TypeLabel(t.Type, t.IsAnime)}{(t.Year is { } y ? $" · {y}" : "")}",
                url = Display.TitleUrl(t.Type, t.TmdbId),
                img = Display.Image(t.PosterPath, "w92"),
            });
            var people = (res.People ?? []).Take(2).Select(p => new
            {
                label = p.Name,
                sub = p.Department ?? "Persona",
                url = $"/persona/{p.Id}",
                img = Display.Image(p.ProfilePath, "w92"),
            });
            return Json(titles.Concat(people));
        }
        catch (CatalogUnavailableException)
        {
            return Json(Array.Empty<object>());
        }
    }

    /// <summary>Alterna tema claro y oscuro (se guarda en una cookie, sin cuenta).</summary>
    [HttpPost("/tema")]
    public IActionResult ToggleTheme(string? volver)
    {
        var next = Request.Cookies[ThemeCookie] == "light" ? "dark" : "light";
        Response.Cookies.Append(ThemeCookie, next, new CookieOptions
        {
            Expires = DateTimeOffset.UtcNow.AddYears(1),
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = Request.IsHttps,
            IsEssential = true,
        });
        return LocalRedirect(!string.IsNullOrEmpty(volver) && Url.IsLocalUrl(volver) ? volver : "/");
    }
}
