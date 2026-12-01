using System.IO.Compression;
using System.Text;
using Lab3.Web.Data;
using Lab3.Web.Infrastructure;
using Lab3.Web.Models;
using Lab3.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Lab3.Web.Controllers;

/// <summary>Avatar, importar de IMDb, exportar datos y borrar la cuenta (PLAN-2 fase 16).</summary>
public class AccountDataController(
    AppDbContext db,
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn,
    Avatars avatars,
    ImportQueue imports,
    ILogger<AccountDataController> logger) : Controller
{
    // ---------- Avatar ----------

    [Authorize]
    [HttpPost("/cuenta/avatar")]
    [RequestSizeLimit(3 * 1024 * 1024)]
    [EnableRateLimiting(RateLimits.Social)]
    public async Task<IActionResult> UploadAvatar(IFormFile? archivo, CancellationToken ct)
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Challenge();
        if (archivo is null)
        {
            TempData["FlashError"] = "Elegí una imagen.";
            return Redirect("/cuenta/perfil");
        }

        var name = await avatars.SaveAsync(user.Id, archivo, ct);
        if (name is null)
        {
            TempData["FlashError"] = "La imagen tiene que ser JPG, PNG o WebP de hasta 2 MB.";
            return Redirect("/cuenta/perfil");
        }

        avatars.Delete(user.AvatarUrl);
        user.AvatarUrl = name;
        await users.UpdateAsync(user);
        TempData["Flash"] = "Foto de perfil actualizada.";
        return Redirect("/cuenta/perfil");
    }

    [Authorize]
    [HttpPost("/cuenta/avatar/borrar")]
    public async Task<IActionResult> DeleteAvatar()
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Challenge();
        avatars.Delete(user.AvatarUrl);
        user.AvatarUrl = null;
        await users.UpdateAsync(user);
        TempData["Flash"] = "Foto de perfil quitada.";
        return Redirect("/cuenta/perfil");
    }

    /// <summary>Sirve el avatar (el nombre es aleatorio y cambia en cada subida: se puede cachear).</summary>
    [HttpGet("/avatar/{name}")]
    public IActionResult Avatar(string name)
    {
        var path = avatars.PathOf(name);
        if (path is null) return NotFound();
        Response.Headers.CacheControl = "public, max-age=604800, immutable";
        return PhysicalFile(path, Avatars.ContentType(name));
    }

    // ---------- Importar de IMDb ----------

    [Authorize]
    [HttpGet("/cuenta/importar")]
    public async Task<IActionResult> Import(CancellationToken ct)
    {
        var me = User.UserId()!;
        var jobs = await db.ImportJobs.Where(j => j.UserId == me).OrderByDescending(j => j.CreatedAt).Take(10)
            .Select(j => new ImportJobItem(j.Id, j.Status, j.Total, j.Processed, j.Imported, j.Skipped, j.Error, j.CreatedAt, j.FinishedAt))
            .ToListAsync(ct);
        return View(jobs);
    }

    [Authorize]
    [HttpPost("/cuenta/importar")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [EnableRateLimiting(RateLimits.Auth)]
    public async Task<IActionResult> Import(IFormFile? archivo, CancellationToken ct)
    {
        var me = User.UserId()!;
        if (archivo is null || archivo.Length is 0 or > 5 * 1024 * 1024)
        {
            TempData["FlashError"] = "Subí el archivo CSV que exporta IMDb (hasta 5 MB).";
            return Redirect("/cuenta/importar");
        }
        if (await db.ImportJobs.AnyAsync(j => j.UserId == me && (j.Status == ImportStatus.Pendiente || j.Status == ImportStatus.Procesando), ct))
        {
            TempData["FlashError"] = "Ya tenés una importación en curso. Esperá a que termine.";
            return Redirect("/cuenta/importar");
        }

        string text;
        using (var reader = new StreamReader(archivo.OpenReadStream(), Encoding.UTF8))
            text = await reader.ReadToEndAsync(ct);
        var rows = ImdbCsv.Read(text);
        if (rows is null || rows.Count == 0)
        {
            TempData["FlashError"] = "El archivo no parece el CSV de IMDb (faltan las columnas “Const” y “Your Rating”).";
            return Redirect("/cuenta/importar");
        }

        var job = new ImportJob { UserId = me, Status = ImportStatus.Pendiente, Total = rows.Count, Csv = text };
        db.ImportJobs.Add(job);
        await db.SaveChangesAsync(ct);
        await imports.EnqueueAsync(job.Id);
        TempData["Flash"] = $"Importando {rows.Count} puntajes. Podés seguir usando el sitio mientras tanto.";
        return Redirect("/cuenta/importar");
    }

    // ---------- Exportar ----------

    [Authorize]
    [HttpGet("/cuenta/exportar")]
    public async Task<IActionResult> Export(CancellationToken ct)
    {
        var me = User.UserId()!;
        var reviews = await db.Reviews.IgnoreQueryFilters().Where(r => r.UserId == me).OrderBy(r => r.CreatedAt)
            .Select(r => new { r.Title.TmdbType, r.Title.TmdbId, r.Title.ImdbId, r.Title.Name, Season = (int?)r.Episode!.SeasonNumber, Ep = (int?)r.Episode!.EpisodeNumber, r.Rating, r.Body, r.HasSpoilers, r.CreatedAt, r.UpdatedAt })
            .ToListAsync(ct);
        var bookmarks = await db.Bookmarks.Where(b => b.UserId == me)
            .Select(b => new { b.Title.TmdbType, b.Title.TmdbId, b.Title.Name, b.Status, b.CreatedAt }).ToListAsync(ct);
        var lists = await db.UserListItems.Where(i => i.List.UserId == me).OrderBy(i => i.ListId).ThenBy(i => i.Position)
            .Select(i => new { List = i.List.Name, i.List.IsPublic, i.Position, i.Title.TmdbType, i.Title.TmdbId, i.Title.Name, i.Note }).ToListAsync(ct);
        var diary = await db.WatchLogs.Where(w => w.UserId == me).OrderBy(w => w.WatchedOn)
            .Select(w => new { w.WatchedOn, w.IsRewatch, w.Title.TmdbType, w.Title.TmdbId, w.Title.Name }).ToListAsync(ct);
        var favoriteTitles = await db.FavoriteTitles.Where(f => f.UserId == me).OrderBy(f => f.CreatedAt)
            .Select(f => new { f.Title.TmdbType, f.Title.TmdbId, f.Title.Name, f.Title.IsAnime, f.CreatedAt }).ToListAsync(ct);
        var favoritePeople = await db.FavoritePeople.Where(f => f.UserId == me).OrderBy(f => f.CreatedAt)
            .Select(f => new { f.Person.TmdbId, f.Person.Name, f.CreatedAt }).ToListAsync(ct);

        using var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(archive, "puntajes_y_reviews.csv", ["tipo", "tmdb_id", "imdb_id", "titulo", "temporada", "episodio", "puntaje", "review", "spoilers", "creada", "editada"],
                reviews.Select(r => new object?[] { r.TmdbType.Slug(), r.TmdbId, r.ImdbId, r.Name, r.Season, r.Ep, r.Rating, r.Body, r.HasSpoilers, r.CreatedAt.ToString("O"), r.UpdatedAt.ToString("O") }));
            Write(archive, "watchlist.csv", ["tipo", "tmdb_id", "titulo", "estado", "agregado"],
                bookmarks.Select(b => new object?[] { b.TmdbType.Slug(), b.TmdbId, b.Name, b.Status, b.CreatedAt.ToString("O") }));
            Write(archive, "listas.csv", ["lista", "publica", "posicion", "tipo", "tmdb_id", "titulo", "nota"],
                lists.Select(l => new object?[] { l.List, l.IsPublic, l.Position + 1, l.TmdbType.Slug(), l.TmdbId, l.Name, l.Note }));
            Write(archive, "diario.csv", ["fecha", "re_visto", "tipo", "tmdb_id", "titulo"],
                diary.Select(d => new object?[] { d.WatchedOn.ToString("yyyy-MM-dd"), d.IsRewatch, d.TmdbType.Slug(), d.TmdbId, d.Name }));
            Write(archive, "favoritos_titulos.csv", ["tipo", "tmdb_id", "titulo", "anime", "agregado"],
                favoriteTitles.Select(f => new object?[] { f.TmdbType.Slug(), f.TmdbId, f.Name, f.IsAnime, f.CreatedAt.ToString("O") }));
            Write(archive, "favoritos_actores.csv", ["tmdb_id", "nombre", "agregado"],
                favoritePeople.Select(f => new object?[] { f.TmdbId, f.Name, f.CreatedAt.ToString("O") }));
        }

        return File(zip.ToArray(), "application/zip", $"lab3-mis-datos-{DateTime.UtcNow:yyyyMMdd}.zip");
    }

    private static void Write(ZipArchive archive, string name, string[] header, IEnumerable<object?[]> rows)
    {
        var entry = archive.CreateEntry(name);
        using var w = new StreamWriter(entry.Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        w.WriteLine(string.Join(",", header));
        foreach (var row in rows) w.WriteLine(string.Join(",", row.Select(Csv)));
    }

    /// <summary>Campo CSV: entre comillas si hace falta. Evita inyección de fórmulas al abrirlo en Excel.</summary>
    public static string Csv(object? value)
    {
        var s = value switch
        {
            null => "",
            bool b => b ? "si" : "no",
            _ => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "",
        };
        if (s.Length > 0 && "=+-@\t\r".Contains(s[0])) s = "'" + s;
        return s.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
    }

    // ---------- Borrar cuenta ----------

    [Authorize]
    [HttpGet("/cuenta/borrar")]
    public IActionResult DeleteAccount() => View(new DeleteAccountViewModel());

    [Authorize]
    [HttpPost("/cuenta/borrar")]
    [EnableRateLimiting(RateLimits.Auth)]
    public async Task<IActionResult> DeleteAccount(DeleteAccountViewModel input)
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Challenge();
        if (!ModelState.IsValid) return View(input);
        if (!await users.CheckPasswordAsync(user, input.Password))
        {
            ModelState.AddModelError(nameof(input.Password), "La contraseña no es correcta.");
            return View(input);
        }

        avatars.Delete(user.AvatarUrl);
        // Cascade: reviews, likes, listas, diario, seguidores, comentarios y notificaciones.
        var result = await users.DeleteAsync(user);
        if (!result.Succeeded)
        {
            logger.LogError("No se pudo borrar la cuenta {UserId}: {Errors}", user.Id, string.Join("; ", result.Errors.Select(e => e.Description)));
            ModelState.AddModelError(string.Empty, "No se pudo borrar la cuenta. Probá de nuevo.");
            return View(input);
        }

        await signIn.SignOutAsync();
        TempData["Flash"] = "Tu cuenta y todos tus datos fueron borrados.";
        return Redirect("/");
    }
}
