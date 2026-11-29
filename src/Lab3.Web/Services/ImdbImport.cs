using System.Text;
using System.Threading.Channels;
using Lab3.Web.Data;
using Lab3.Web.Services.Catalog;
using Lab3.Web.Services.Tmdb;
using Microsoft.EntityFrameworkCore;

namespace Lab3.Web.Services;

/// <summary>Una fila del CSV "Your ratings" que exporta IMDb.</summary>
public record ImdbRating(string ImdbId, int Rating, string? TitleType, DateOnly? DateRated);

/// <summary>Parser del CSV de IMDb (RFC 4180: comillas, comas dentro de títulos).</summary>
public static class ImdbCsv
{
    public static List<string[]> Parse(string text)
    {
        var rows = new List<string[]>();
        var row = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else field.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { row.Add(field.ToString()); field.Clear(); }
            else if (c is '\n' or '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(field.ToString()); field.Clear();
                if (row.Count > 1 || row[0].Length > 0) rows.Add([.. row]);
                row.Clear();
            }
            else field.Append(c);
        }
        if (field.Length > 0 || row.Count > 0) { row.Add(field.ToString()); rows.Add([.. row]); }
        return rows;
    }

    /// <summary>Lee las filas válidas. Null si no es el CSV de IMDb (faltan las columnas Const o Your Rating).</summary>
    public static List<ImdbRating>? Read(string text)
    {
        var rows = Parse(text.TrimStart('﻿'));
        if (rows.Count == 0) return null;
        var header = rows[0].Select(h => h.Trim()).ToList();
        var iConst = header.IndexOf("Const");
        var iRating = header.IndexOf("Your Rating");
        if (iConst < 0 || iRating < 0) return null;
        var iType = header.IndexOf("Title Type");
        var iDate = header.IndexOf("Date Rated");

        var result = new List<ImdbRating>();
        foreach (var r in rows.Skip(1))
        {
            if (r.Length <= Math.Max(iConst, iRating)) continue;
            var id = r[iConst].Trim();
            if (!id.StartsWith("tt", StringComparison.Ordinal) || id.Length > 12 || !id[2..].All(char.IsAsciiDigit)) continue;
            if (!int.TryParse(r[iRating].Trim(), out var rating) || rating is < 1 or > 10) continue;
            var type = iType >= 0 && iType < r.Length ? r[iType].Trim() : null;
            DateOnly? date = iDate >= 0 && iDate < r.Length && DateOnly.TryParse(r[iDate].Trim(), System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null;
            result.Add(new ImdbRating(id, rating, type, date));
        }
        return result;
    }
}

public sealed record FindHolder(TmdbFindResult? Found);

/// <summary>Cola de importaciones pendientes (la procesa ImdbImportWorker en segundo plano).</summary>
public sealed class ImportQueue
{
    private readonly Channel<int> _channel = Channel.CreateUnbounded<int>();
    public ValueTask EnqueueAsync(int jobId) => _channel.Writer.WriteAsync(jobId);
    public IAsyncEnumerable<int> ReadAllAsync(CancellationToken ct) => _channel.Reader.ReadAllAsync(ct);
}

/// <summary>
/// Procesa los CSV de IMDb: busca cada tt… en TMDB (/find) y guarda el puntaje (sin texto).
/// No pisa puntajes que el usuario ya tenga. Respeta un límite de pedidos para no saturar TMDB.
/// </summary>
public sealed class ImdbImportWorker(IServiceScopeFactory scopes, ImportQueue queue, ILogger<ImdbImportWorker> logger) : BackgroundService
{
    /// <summary>Pausa entre títulos (≈10 por segundo, cada uno son hasta 2 pedidos a TMDB).</summary>
    public static TimeSpan Delay { get; set; } = TimeSpan.FromMilliseconds(100);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Retomar lo que quedó a medias si la app se reinició.
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var pending = await db.ImportJobs.Where(j => j.Status == ImportStatus.Pendiente || j.Status == ImportStatus.Procesando)
                .Select(j => j.Id).ToListAsync(stoppingToken);
            foreach (var id in pending) await queue.EnqueueAsync(id);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "No se pudieron retomar importaciones pendientes");
        }

        await foreach (var jobId in queue.ReadAllAsync(stoppingToken))
        {
            try { await ProcessAsync(jobId, stoppingToken); }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { logger.LogError(ex, "Falló la importación {JobId}", jobId); }
        }
    }

    public async Task ProcessAsync(int jobId, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tmdb = scope.ServiceProvider.GetRequiredService<ITmdbClient>();
        var catalog = scope.ServiceProvider.GetRequiredService<ICatalogService>();
        var cache = scope.ServiceProvider.GetRequiredService<ApiCache>();

        var job = await db.ImportJobs.FirstOrDefaultAsync(j => j.Id == jobId, ct);
        if (job is null || job.Status is ImportStatus.Terminado or ImportStatus.Error) return;
        var rows = ImdbCsv.Read(job.Csv ?? "") ?? [];
        job.Status = ImportStatus.Procesando;
        job.Total = rows.Count;
        await db.SaveChangesAsync(ct);

        try
        {
            // Si se reinició a mitad, sigue desde donde quedó.
            foreach (var row in rows.Skip(job.Processed))
            {
                var imported = await ImportRowAsync(db, tmdb, catalog, cache, job.UserId, row, ct);
                if (imported) job.Imported++; else job.Skipped++;
                job.Processed++;
                if (job.Processed % 10 == 0) await db.SaveChangesAsync(ct);
                if (Delay > TimeSpan.Zero) await Task.Delay(Delay, ct);
            }
            job.Status = ImportStatus.Terminado;
        }
        catch (CatalogUnavailableException ex)
        {
            job.Status = ImportStatus.Error;
            job.Error = "TMDB no respondió. Probá de nuevo más tarde: lo que ya se importó queda guardado.";
            logger.LogWarning("Importación {JobId} cortada: {Message}", jobId, ex.Message);
        }

        job.FinishedAt = DateTime.UtcNow;
        job.Csv = null; // no guardar el archivo más de lo necesario
        await db.SaveChangesAsync(ct);
    }

    private static async Task<bool> ImportRowAsync(AppDbContext db, ITmdbClient tmdb, ICatalogService catalog, ApiCache cache, string userId, ImdbRating row, CancellationToken ct)
    {
        // Episodios sueltos de IMDb no tienen equivalente directo: se saltean.
        if (row.TitleType is { } t && t.Contains("Episode", StringComparison.OrdinalIgnoreCase)) return false;

        var holder = await cache.GetOrCreateAsync($"tmdb:v1:find:{row.ImdbId}", TimeSpan.FromDays(30),
            async c => new FindHolder(await tmdb.FindByImdbIdAsync(row.ImdbId, c)), ct);
        if (holder.Found is not { } found) return false;

        var title = await catalog.EnsureTitleAsync(found.Type, found.TmdbId, ct);
        if (title is null) return false;

        var exists = await db.Reviews.IgnoreQueryFilters().AnyAsync(r => r.UserId == userId && r.TitleId == title.Id && r.EpisodeId == null, ct);
        if (exists) return false; // no pisar lo que ya puntuó en Lab3

        var when = row.DateRated is { } d ? d.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc) : DateTime.UtcNow;
        db.Reviews.Add(new Review { UserId = userId, TitleId = title.Id, Rating = row.Rating, Body = "", CreatedAt = when, UpdatedAt = when });
        await db.SaveChangesAsync(ct);
        return true;
    }
}
