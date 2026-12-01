using System.Globalization;
using Lab3.Web.Data;
using Lab3.Web.Infrastructure;
using Lab3.Web.Services.Tmdb;
using Microsoft.EntityFrameworkCore;

namespace Lab3.Web.Services;

/// <summary>
/// Detecta novedades de los favoritos (PLAN-3 fase 21): otra entrega de la saga de una película favorita
/// o una película nueva de un actor favorito. Se corre al favoritear y una vez por día (<see cref="FavoritesWatcher"/>).
/// </summary>
public sealed class FavoriteNews(ITmdbClient tmdb, ApiCache cache, AppDbContext db, TimeProvider clock, ILogger<FavoriteNews> logger)
{
    /// <summary>Las fichas de persona se cachean 7 días; acá importa enterarse rápido de un anuncio.</summary>
    public static readonly TimeSpan CheckTtl = TimeSpan.FromHours(24);
    /// <summary>Una película estrenada hace más de esto ya no es "novedad".</summary>
    public const int WindowDays = 60;
    /// <summary>Solo papeles importantes: los primeros del reparto (0 = protagonista).</summary>
    public const int MaxCastOrder = 10;
    private const int DocumentaryGenre = 99;
    /// <summary>Fecha de sincronización "vieja": la ficha completa se pide la primera vez que alguien la abre.</summary>
    private static readonly DateTime NeverSynced = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public async Task<int> CheckCollectionAsync(int collectionId, CancellationToken ct = default)
    {
        var news = await cache.GetOrCreateAsync($"tmdb:v1:news:collection:{collectionId}", CheckTtl, async c =>
        {
            var col = await tmdb.GetCollectionAsync(collectionId, c);
            return new CollectionNews(col?.Name, col?.Parts.Select(ToCandidate).ToList() ?? []);
        }, ct);
        if (news.Name is null) return 0;
        return await SaveAsync(news.Parts.Where(IsNews).ToList(), ReleaseReason.Saga, collectionId, news.Name, null, ct);
    }

    public async Task<int> CheckPersonAsync(Person person, CancellationToken ct = default)
    {
        var news = await cache.GetOrCreateAsync($"tmdb:v1:news:person:{person.TmdbId}", CheckTtl, async c =>
        {
            var p = await tmdb.GetPersonAsync(person.TmdbId, null, c);
            return new PersonNews((p?.CombinedCredits?.Cast ?? []).Where(IsLeadMovieRole).Select(ToCandidate).ToList());
        }, ct);
        var fresh = news.Movies.Where(IsNews).GroupBy(m => m.TmdbId).Select(g => g.First()).ToList();
        return await SaveAsync(fresh, ReleaseReason.Actor, null, null, person.Id, ct);
    }

    /// <summary>Al favoritear: si TMDB no responde, la novedad aparece con la revisión diaria.</summary>
    public async Task TryCheckCollectionAsync(int collectionId, CancellationToken ct = default)
    {
        try { await CheckCollectionAsync(collectionId, ct); }
        catch (CatalogUnavailableException ex) { logger.LogWarning("Novedades de la saga {Id} pendientes: {Message}", collectionId, ex.Message); }
    }

    public async Task TryCheckPersonAsync(Person person, CancellationToken ct = default)
    {
        try { await CheckPersonAsync(person, ct); }
        catch (CatalogUnavailableException ex) { logger.LogWarning("Novedades de {Name} pendientes: {Message}", person.Name, ex.Message); }
    }

    /// <summary>
    /// Revisión diaria: cada saga y cada actor distinto una sola vez, aunque lo tengan muchos usuarios,
    /// con una pausa entre pedidos para no pasar el rate limit de TMDB.
    /// </summary>
    public async Task<(int Checked, int Found)> CheckAllAsync(TimeSpan pause, CancellationToken ct = default)
    {
        var collections = await db.FavoriteTitles
            .Where(f => f.Title.CollectionId != null)
            .Select(f => f.Title.CollectionId!.Value)
            .Distinct()
            .ToListAsync(ct);
        var people = await db.People
            .Where(p => db.FavoritePeople.Any(f => f.PersonId == p.Id))
            .ToListAsync(ct);

        int checkedCount = 0, found = 0;
        foreach (var id in collections)
        {
            found += await CheckCollectionAsync(id, ct);
            checkedCount++;
            if (pause > TimeSpan.Zero) await Task.Delay(pause, clock, ct);
        }
        foreach (var person in people)
        {
            found += await CheckPersonAsync(person, ct);
            checkedCount++;
            if (pause > TimeSpan.Zero) await Task.Delay(pause, clock, ct);
        }
        return (checkedCount, found);
    }

    // ---------- Reglas ----------

    /// <summary>Película donde el actor tiene un papel importante (no cameos, documentales ni apariciones como sí mismo).</summary>
    public static bool IsLeadMovieRole(TmdbItem credit) =>
        credit.MediaType == "movie"
        && credit.Order is null or <= MaxCastOrder
        && credit.GenreIds?.Contains(DocumentaryGenre) != true
        && !IsSelf(credit.Character);

    private static bool IsSelf(string? character) =>
        character is not null && (character.Contains("self", StringComparison.OrdinalIgnoreCase)
                                  || character.Contains("selves", StringComparison.OrdinalIgnoreCase)
                                  || character.Contains("mismo", StringComparison.OrdinalIgnoreCase)
                                  || character.Contains("misma", StringComparison.OrdinalIgnoreCase));

    /// <summary>Sin fecha (anunciada), futura o estrenada hace menos de <see cref="WindowDays"/> días.</summary>
    private bool IsNews(Candidate c) => ParseDate(c.ReleaseDate) is not { } date || date >= Display.Today(clock).AddDays(-WindowDays);

    private static Candidate ToCandidate(TmdbItem i) =>
        new(i.Id, i.Title ?? i.Name ?? "", i.OriginalTitle, i.PosterPath, i.ReleaseDate, string.IsNullOrWhiteSpace(i.Character) ? null : i.Character);

    private static DateOnly? ParseDate(string? s) =>
        DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    // ---------- Guardado ----------

    private async Task<int> SaveAsync(List<Candidate> candidates, ReleaseReason reason, int? collectionId, string? collectionName, int? personId, CancellationToken ct)
    {
        candidates = candidates.Where(c => c.TmdbId > 0 && c.Name.Length > 0).ToList();
        if (candidates.Count == 0) return 0;

        // 1) Cada película nueva como fila de Titles (con lo que ya trae el crédito o la saga).
        var ids = candidates.Select(c => c.TmdbId).ToList();
        var titles = await db.Titles.Where(t => t.TmdbType == TmdbType.Movie && ids.Contains(t.TmdbId)).ToDictionaryAsync(t => t.TmdbId, ct);
        foreach (var c in candidates)
        {
            var date = ParseDate(c.ReleaseDate);
            if (!titles.TryGetValue(c.TmdbId, out var title))
            {
                title = new Title
                {
                    TmdbType = TmdbType.Movie,
                    TmdbId = c.TmdbId,
                    Name = Truncate(c.Name, 300),
                    OriginalName = c.OriginalName is null ? null : Truncate(c.OriginalName, 300),
                    PosterPath = c.PosterPath,
                    ReleaseDate = date,
                    Year = date?.Year,
                    LastSyncedAt = NeverSynced,
                };
                db.Titles.Add(title);
                titles[c.TmdbId] = title;
            }
            else if (date is not null && title.ReleaseDate != date)
            {
                // Cambió la fecha de estreno.
                title.ReleaseDate = date;
                title.Year = date.Value.Year;
            }
        }
        if (!await TrySaveAsync(ct))
            titles = await db.Titles.Where(t => t.TmdbType == TmdbType.Movie && ids.Contains(t.TmdbId)).ToDictionaryAsync(t => t.TmdbId, ct);

        // 2) La novedad, si no estaba.
        var titleIds = titles.Values.Select(t => t.Id).ToList();
        var existing = (await db.RelatedReleases
            .Where(r => titleIds.Contains(r.TitleId) && (reason == ReleaseReason.Saga ? r.CollectionId == collectionId : r.PersonId == personId))
            .Select(r => r.TitleId)
            .ToListAsync(ct)).ToHashSet();
        var now = clock.GetUtcNow().UtcDateTime;
        var added = 0;
        foreach (var c in candidates)
        {
            if (!titles.TryGetValue(c.TmdbId, out var title) || !existing.Add(title.Id)) continue;
            db.RelatedReleases.Add(new RelatedRelease
            {
                TitleId = title.Id,
                Reason = reason,
                CollectionId = collectionId,
                CollectionName = collectionName is null ? null : Truncate(collectionName, 200),
                PersonId = personId,
                Character = c.Character is null ? null : Truncate(c.Character, 200),
                DetectedAt = now,
            });
            added++;
        }
        if (!await TrySaveAsync(ct)) return 0; // Otro proceso las guardó al mismo tiempo.
        if (added > 0) logger.LogInformation("Novedades: {Count} nuevas ({Reason} {Id})", added, reason, collectionId ?? personId);
        return added;
    }

    private async Task<bool> TrySaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];

    private sealed record Candidate(int TmdbId, string Name, string? OriginalName, string? PosterPath, string? ReleaseDate, string? Character);
    private sealed record CollectionNews(string? Name, List<Candidate> Parts);
    private sealed record PersonNews(List<Candidate> Movies);
}

/// <summary>Revisa las novedades de todos los favoritos una vez por día (PLAN-3 fase 21).</summary>
public sealed class FavoritesWatcher(IServiceScopeFactory scopes, TimeProvider clock, ILogger<FavoritesWatcher> logger) : BackgroundService
{
    /// <summary>4 pedidos por segundo como máximo, como el importador de IMDb.</summary>
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(250);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Primera pasada unos minutos después de arrancar, después cada 24 h.
        await Task.Delay(TimeSpan.FromMinutes(10), clock, stoppingToken);
        using var timer = new PeriodicTimer(TimeSpan.FromHours(24), clock);
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var (checkedCount, found) = await scope.ServiceProvider.GetRequiredService<FavoriteNews>().CheckAllAsync(Pause, stoppingToken);
                logger.LogInformation("Novedades de favoritos: {Checked} revisados, {Found} nuevas", checkedCount, found);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "No se pudieron revisar las novedades de favoritos");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
