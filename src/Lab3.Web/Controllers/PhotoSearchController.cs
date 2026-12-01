using System.Security.Cryptography;
using Lab3.Web.Data;
using Lab3.Web.Infrastructure;
using Lab3.Web.Models;
using Lab3.Web.Services;
using Lab3.Web.Services.Catalog;
using Lab3.Web.Services.Gemini;
using Lab3.Web.Services.Tmdb;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Lab3.Web.Controllers;

/// <summary>
/// Buscar un actor por foto con Gemini (PLAN-3 fase 22). Gemini sugiere nombres y cada uno se confirma en TMDB:
/// nunca se muestra un nombre que no sea un actor del catálogo. La foto se procesa en memoria y no se guarda.
/// </summary>
[Authorize]
[Route("personas/buscar-por-foto")]
public class PhotoSearchController(
    IGeminiClient gemini,
    ICatalogService catalog,
    AppDbContext db,
    ApiCache cache,
    IOptions<GeminiOptions> options,
    IRemoteImageFetcher remoteImages,
    TimeProvider clock,
    ILogger<PhotoSearchController> logger) : Controller
{
    public const long MaxBytes = 4 * 1024 * 1024;
    public const string NotFoundMessage = "Gemini no pudo detectar un actor famoso. Probá con otra foto.";
    public const string UnavailableMessage = "La búsqueda por foto no está disponible ahora. Probá más tarde.";
    public const string OverloadedMessage = "Gemini está saturado o tardó demasiado en responder (es del lado de Google). Probá de nuevo en un minuto.";
    /// <summary>La misma foto no vuelve a gastar cuota de Gemini.</summary>
    private static readonly TimeSpan CacheTtl = TimeSpan.FromDays(30);

    private readonly GeminiOptions _opt = options.Value;

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var model = NewModel();
        model.UsedToday = await UsedTodayAsync(User.UserId()!, ct);
        return View(model);
    }

    [HttpPost("")]
    [RequestSizeLimit(5 * 1024 * 1024)]
    [EnableRateLimiting(RateLimits.Photo)]
    public async Task<IActionResult> Search(IFormFile? foto, string? url, CancellationToken ct)
    {
        var me = User.UserId()!;
        var model = NewModel();
        model.Searched = true;
        model.UsedToday = await UsedTodayAsync(me, ct);
        if (!model.Enabled) return Show(model);

        // 1) Topes diarios (por usuario y del sitio), contados en PhotoSearches. Antes de bajar nada.
        var since = Now.AddHours(-24);
        if (model.UsedToday >= _opt.DailyPerUser)
            return WithError(model, "Llegaste al límite de búsquedas por foto de hoy.");
        if (await db.PhotoSearches.CountAsync(p => p.CreatedAt > since, ct) >= _opt.DailyTotal)
            return WithError(model, "Se alcanzó el límite de búsquedas por foto de hoy en Lab3. Probá mañana.");

        // 2) La foto: subida desde la PC o bajada de una URL pública (con defensa contra SSRF).
        byte[] image;
        var fromUrl = false;
        if (foto is { Length: > 0 })
        {
            if (foto.Length > MaxBytes)
                return WithError(model, "La foto tiene que pesar hasta 4 MB.");
            using var ms = new MemoryStream((int)foto.Length);
            await foto.CopyToAsync(ms, ct);
            image = ms.ToArray();
        }
        else if (!string.IsNullOrWhiteSpace(url))
        {
            try
            {
                image = await remoteImages.FetchAsync(url, MaxBytes, ct);
                fromUrl = true;
            }
            catch (RemoteImageException ex)
            {
                return WithError(model, ex.Message);
            }
        }
        else
        {
            return WithError(model, "Elegí una foto o pegá la URL de una imagen.");
        }

        // Contenido real (no la extensión ni el Content-Type que diga el sitio).
        var mime = Avatars.Detect(image) switch
        {
            "jpg" => "image/jpeg",
            "png" => "image/png",
            "webp" => "image/webp",
            _ => null,
        };
        if (mime is null)
            return WithError(model, fromUrl ? "Esa URL no lleva a una imagen JPG, PNG o WebP." : "La foto tiene que ser JPG, PNG o WebP.");

        // 3) Gemini (o el cache, si la misma foto ya se buscó).
        var hash = Convert.ToHexString(SHA256.HashData(image)).ToLowerInvariant();
        ActorGuess guess;
        try
        {
            guess = await cache.GetOrCreateAsync($"gemini:v1:{hash}", CacheTtl, c => gemini.IdentifyActorAsync(image, mime, c), ct);
        }
        catch (GeminiUnavailableException ex)
        {
            logger.LogWarning(ex, "Gemini no disponible: {Message}", ex.Message);
            // El motivo real (key inválida, modelo inexistente, sin cuota…) solo lo ve el admin.
            if (User.IsInRole(Roles.Admin)) model.ErrorDetail = ex.Message;
            return WithError(model, ex.Overloaded ? OverloadedMessage : UnavailableMessage);
        }
        if (guess.BlockReason is not null) logger.LogInformation("Gemini no devolvió candidatos: {Reason}", guess.BlockReason);

        // 4) Cada nombre se confirma en TMDB. Lo que no es un actor del catálogo se descarta.
        string? catalogError = null;
        int? matchedPersonId = null;
        try
        {
            var seen = new HashSet<int>();
            foreach (var candidate in guess.Candidates)
            {
                var person = await catalog.FindActorAsync(candidate.Name, ct);
                if (person is null || !seen.Add(person.Id)) continue;
                model.Matches.Add(new PhotoMatch(person, ConfidenceLabel(candidate.Confidence), candidate.Confidence < 0.45, false));
            }
            if (model.Matches.Count > 0)
                matchedPersonId = (await catalog.EnsurePersonAsync(model.Matches[0].Person.Id, ct))?.Id;
        }
        catch (CatalogUnavailableException ex)
        {
            logger.LogWarning("TMDB no disponible en la búsqueda por foto: {Message}", ex.Message);
            catalogError = "El catálogo no responde. Probá de nuevo en un rato.";
        }

        // Gemini se llamó (o se usó su cache): la búsqueda cuenta para el tope. Solo se guarda el hash de la foto.
        db.PhotoSearches.Add(new PhotoSearch { UserId = me, ImageHash = hash, CreatedAt = Now, MatchedPersonId = matchedPersonId });
        await db.SaveChangesAsync(ct);
        model.UsedToday++;

        if (catalogError is not null)
            return WithError(model, catalogError);
        if (model.Matches.Count == 0)
            return WithError(model, NotFoundMessage);

        // Marcar los que ya son favoritos.
        var ids = model.Matches.Select(m => m.Person.Id).ToList();
        var favorites = await db.FavoritePeople.Where(f => f.UserId == me && ids.Contains(f.Person.TmdbId)).Select(f => f.Person.TmdbId).ToListAsync(ct);
        model.Matches = model.Matches.Select(m => m with { IsFavorite = favorites.Contains(m.Person.Id) }).ToList();
        return Show(model);
    }

    public static string ConfidenceLabel(double confidence) => confidence switch
    {
        >= 0.75 => "Alta",
        >= 0.45 => "Media",
        _ => "Baja",
    };

    private PhotoSearchViewModel NewModel() => new() { Enabled = gemini.IsConfigured, DailyLimit = _opt.DailyPerUser };

    private IActionResult WithError(PhotoSearchViewModel model, string error)
    {
        model.Error = error;
        return Show(model);
    }

    /// <summary>Desde el popup (fetch) se devuelve solo el resultado; sin JS, la página completa.</summary>
    private IActionResult Show(PhotoSearchViewModel model) =>
        Request.Headers.ContainsKey(PartialHeader) ? PartialView("_Result", model) : View("Index", model);

    /// <summary>Header que manda el JS del popup para recibir solo el resultado.</summary>
    public const string PartialHeader = "X-Lab3-Partial";

    private Task<int> UsedTodayAsync(string me, CancellationToken ct)
    {
        var since = Now.AddHours(-24);
        return db.PhotoSearches.CountAsync(p => p.UserId == me && p.CreatedAt > since, ct);
    }

    private DateTime Now => clock.GetUtcNow().UtcDateTime;
}
