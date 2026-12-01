using System.Text.Json;
using Lab3.Web.Data;
using Lab3.Web.Services.Tmdb;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Lab3.Web.Services.Catalog;

public interface ICatalogService
{
    Task<HomeLists> GetHomeAsync(CancellationToken ct = default);
    Task<SearchResults> SearchAsync(string query, int page, CancellationToken ct = default);
    /// <summary>Null si el título no existe en TMDB.</summary>
    Task<TitleDetail?> GetDetailAsync(TmdbType type, int tmdbId, CancellationToken ct = default);
    /// <summary>Crea o actualiza la fila local del título (PLAN.md §5: se crea al abrirlo, reseñarlo o guardarlo).</summary>
    Task<Title?> EnsureTitleAsync(TmdbType type, int tmdbId, CancellationToken ct = default);
    Task<Title> SyncTitleAsync(TitleDetail detail, CancellationToken ct = default);
    /// <summary>
    /// Temporada con sus episodios (cache 24 h). Null si no existe.
    /// Con <paramref name="originalLanguage"/> (ej: "ja") cada episodio trae su nombre original como subtítulo.
    /// </summary>
    Task<SeasonDetail?> GetSeasonAsync(int tvId, int season, string? originalLanguage = null, CancellationToken ct = default);
    /// <summary>Director, guion e invitados de un episodio (cache 24 h).</summary>
    Task<EpisodeCredits?> GetEpisodeCreditsAsync(int tvId, int season, int episode, CancellationToken ct = default);
    /// <summary>Órdenes alternativos de episodios de la serie (cache 7 días).</summary>
    Task<List<EpisodeGroupInfo>> GetEpisodeGroupsAsync(int tvId, CancellationToken ct = default);
    Task<EpisodeGroupDetail?> GetEpisodeGroupAsync(string groupId, string? originalLanguage = null, CancellationToken ct = default);
    /// <summary>Crea o actualiza la fila local del episodio (se crea al reseñarlo o abrirlo).</summary>
    Task<Episode> SyncEpisodeAsync(Title series, EpisodeSummary ep, CancellationToken ct = default);
    /// <summary>Crea de una vez las filas de episodio que falten (para marcar una temporada entera). Clave: número de episodio.</summary>
    Task<Dictionary<int, Episode>> EnsureEpisodesAsync(Title series, IReadOnlyCollection<EpisodeSummary> episodes, CancellationToken ct = default);

    /// <summary>Persona con biografía (respaldo en inglés) y filmografía (cache 7 días). Null si no existe.</summary>
    Task<PersonDetail?> GetPersonAsync(int id, CancellationToken ct = default);
    /// <summary>Crea o actualiza la fila local de la persona (cada 7 días). Null si no existe en TMDB (PLAN-3 fase 20).</summary>
    Task<Person?> EnsurePersonAsync(int tmdbId, CancellationToken ct = default);
    /// <summary>El actor o actriz que mejor coincide con el nombre (cache 1 h). Null si TMDB no tiene un actor con ese nombre.</summary>
    Task<PersonCard?> FindActorAsync(string name, CancellationToken ct = default);
    /// <summary>Reparto y equipo completos de un título (cache 24 h).</summary>
    Task<FullCredits?> GetFullCreditsAsync(TmdbType type, int id, CancellationToken ct = default);
    Task<(List<PersonCard> People, int TotalPages)> GetPopularPeopleAsync(int page, CancellationToken ct = default);
    /// <summary>Saga o colección con todas sus películas en orden (cache 24 h).</summary>
    Task<CollectionDetail?> GetCollectionAsync(int id, CancellationToken ct = default);
    /// <summary>Galería de fondos y pósters (cache 7 días).</summary>
    Task<Gallery?> GetGalleryAsync(TmdbType type, int id, CancellationToken ct = default);
}

/// <summary>Normaliza TMDB a DTOs, marca IsAnime y maneja el cache. Los controllers solo hablan con este servicio.</summary>
public sealed class CatalogService(
    ITmdbClient tmdb,
    ApiCache cache,
    AppDbContext db,
    IOptions<TmdbOptions> options,
    TimeProvider clock) : ICatalogService
{
    // PLAN.md §6: listas del home cada 6 h, detalle cada 24 h.
    private static readonly TimeSpan HomeTtl = TimeSpan.FromHours(6);
    private static readonly TimeSpan DetailTtl = TimeSpan.FromHours(24);
    private static readonly TimeSpan SearchTtl = TimeSpan.FromHours(1);
    private static readonly TimeSpan PersonTtl = TimeSpan.FromDays(7);
    private const int CardsPerRow = 18;

    private readonly TmdbOptions _opt = options.Value;

    public async Task<HomeLists> GetHomeAsync(CancellationToken ct = default)
    {
        var lang = _opt.Language;
        var movies = await cache.GetOrCreateAsync($"tmdb:trending:movie:week:{lang}", HomeTtl,
            async c => Cards(await tmdb.GetTrendingAsync(TmdbType.Movie, c), TmdbType.Movie), ct);
        var tv = await cache.GetOrCreateAsync($"tmdb:trending:tv:week:{lang}", HomeTtl,
            async c => Cards(await tmdb.GetTrendingAsync(TmdbType.Tv, c), TmdbType.Tv), ct);
        var anime = await cache.GetOrCreateAsync($"tmdb:anime:tv:popular:{lang}", HomeTtl,
            async c => Cards(await tmdb.DiscoverAnimeAsync(TmdbType.Tv, c), TmdbType.Tv, forceAnime: true), ct);

        return new HomeLists(movies, tv, anime);
    }

    public async Task<SearchResults> SearchAsync(string query, int page, CancellationToken ct = default)
    {
        query = query.Trim();
        page = Math.Clamp(page, 1, 500);
        if (query.Length == 0) return new SearchResults([], 1, 0);

        var key = $"tmdb:v2:search:{_opt.Language}:{page}:{ApiCache.Hash(query.ToLowerInvariant())}";
        return await cache.GetOrCreateAsync(key, SearchTtl, async c =>
        {
            var res = await tmdb.SearchMultiAsync(query, page, c);
            var items = res.Results
                .Select(r => (item: r, type: TmdbMapper.TypeOf(r)))
                .Where(x => x.type is not null)
                .Select(x => TmdbMapper.ToCard(x.item, x.type!.Value))
                .ToList();
            var people = res.Results.Where(r => r.MediaType == "person").Select(PeopleMapper.ToCard).ToList();
            return new SearchResults(items, Math.Max(res.Page, 1), Math.Min(res.TotalPages, 500), people);
        }, ct);
    }

    public async Task<TitleDetail?> GetDetailAsync(TmdbType type, int tmdbId, CancellationToken ct = default)
    {
        // v2: el DTO suma ReleaseDate. v3: similares desde "recommendations". v4: temporadas. v5: idioma original y próximo episodio. v6: IDs del reparto. v7: ficha técnica.
        var key = $"tmdb:v7:{TmdbClient.Segment(type)}:{tmdbId}:{_opt.Language}:{_opt.WatchRegion}";
        // Un 404 también se cachea (como null) para no repetir el pedido a TMDB.
        var holder = await cache.GetOrCreateAsync(key, DetailTtl, async c =>
        {
            var item = await tmdb.GetDetailAsync(type, tmdbId, c);
            return new DetailHolder(item is null ? null : TmdbMapper.ToDetail(item, type, _opt.WatchRegion));
        }, ct);
        return holder.Detail;
    }

    public async Task<Title?> EnsureTitleAsync(TmdbType type, int tmdbId, CancellationToken ct = default)
    {
        var existing = await db.Titles.FirstOrDefaultAsync(t => t.TmdbType == type && t.TmdbId == tmdbId, ct);
        if (existing is not null && existing.LastSyncedAt > Now - DetailTtl)
            return existing;

        var detail = await GetDetailAsync(type, tmdbId, ct);
        if (detail is null) return existing;
        return await SyncTitleAsync(detail, ct);
    }

    public async Task<Title> SyncTitleAsync(TitleDetail d, CancellationToken ct = default)
    {
        var title = await db.Titles.FirstOrDefaultAsync(t => t.TmdbType == d.Type && t.TmdbId == d.TmdbId, ct);
        if (title is not null && title.LastSyncedAt > Now - DetailTtl)
        {
            // La saga se empezó a guardar después (PLAN-3): se completa sin esperar a la próxima sincronización.
            if (title.CollectionId != d.Facts?.Collection?.Id)
            {
                title.CollectionId = d.Facts?.Collection?.Id;
                title.CollectionName = d.Facts?.Collection is { } saga ? Truncate(saga.Name, 200) : null;
                await db.SaveChangesAsync(ct);
            }
            return title;
        }

        if (title is null)
        {
            title = new Title { TmdbType = d.Type, TmdbId = d.TmdbId };
            db.Titles.Add(title);
        }

        title.Name = Truncate(d.Name, 300);
        title.OriginalName = d.OriginalName is null ? null : Truncate(d.OriginalName, 300);
        title.Year = d.Year;
        title.RuntimeMinutes = d.RuntimeMinutes;
        title.ReleaseDate = d.ReleaseDate;
        title.Overview = d.Overview;
        title.PosterPath = d.PosterPath;
        title.BackdropPath = d.BackdropPath;
        title.GenresJson = JsonSerializer.Serialize(d.Genres);
        title.ImdbId = d.ImdbId;
        title.TrailerYoutubeKey = d.TrailerKey;
        title.IsAnime = d.IsAnime;
        title.CollectionId = d.Facts?.Collection?.Id;
        title.CollectionName = d.Facts?.Collection is { } col ? Truncate(col.Name, 200) : null;
        title.LastSyncedAt = Now;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Otro request creó el mismo título en paralelo (índice único): usar ese.
            db.ChangeTracker.Clear();
            title = await db.Titles.FirstAsync(t => t.TmdbType == d.Type && t.TmdbId == d.TmdbId, ct);
        }

        return title;
    }

    public async Task<SeasonDetail?> GetSeasonAsync(int tvId, int season, string? originalLanguage = null, CancellationToken ct = default)
    {
        if (season < 0 || season > 200) return null;
        var origCode = TmdbMapper.OriginalLanguageCode(originalLanguage);
        var key = $"tmdb:v2:tv:{tvId}:season:{season}:{_opt.Language}:{origCode ?? "-"}";
        var holder = await cache.GetOrCreateAsync(key, DetailTtl, async c =>
        {
            var es = await tmdb.GetSeasonAsync(tvId, season, null, c);
            if (es is null) return new SeasonHolder(null);
            var (en, orig) = await OtherLanguagesAsync(origCode, TmdbMapper.NeedsEnglish(es),
                lang => tmdb.GetSeasonAsync(tvId, season, lang, c));
            return new SeasonHolder(TmdbMapper.ToSeason(es, tvId, en, orig));
        }, ct);
        return holder.Season;
    }

    public async Task<EpisodeCredits?> GetEpisodeCreditsAsync(int tvId, int season, int episode, CancellationToken ct = default)
    {
        var key = $"tmdb:v1:tv:{tvId}:season:{season}:episode:{episode}:credits";
        var holder = await cache.GetOrCreateAsync(key, DetailTtl, async c =>
        {
            var e = await tmdb.GetEpisodeAsync(tvId, season, episode, c);
            return new CreditsHolder(e is null ? null : TmdbMapper.ToCredits(e));
        }, ct);
        return holder.Credits;
    }

    public async Task<List<EpisodeGroupInfo>> GetEpisodeGroupsAsync(int tvId, CancellationToken ct = default) =>
        await cache.GetOrCreateAsync($"tmdb:v1:tv:{tvId}:episode_groups:{_opt.Language}", TimeSpan.FromDays(7), async c =>
            (await tmdb.GetEpisodeGroupsAsync(tvId, c)).Results
                .Where(g => g.EpisodeCount > 0 && g.GroupCount > 0)
                .Select(TmdbMapper.ToGroupInfo)
                .ToList(), ct);

    public async Task<EpisodeGroupDetail?> GetEpisodeGroupAsync(string groupId, string? originalLanguage = null, CancellationToken ct = default)
    {
        // Los IDs de TMDB son hexadecimales: se valida para no armar claves ni URLs raras.
        if (groupId.Length is < 10 or > 40 || !groupId.All(char.IsAsciiLetterOrDigit)) return null;
        var origCode = TmdbMapper.OriginalLanguageCode(originalLanguage);
        var key = $"tmdb:v1:episode_group:{groupId}:{_opt.Language}:{origCode ?? "-"}";
        var holder = await cache.GetOrCreateAsync(key, DetailTtl, async c =>
        {
            var es = await tmdb.GetEpisodeGroupAsync(groupId, null, c);
            if (es is null) return new GroupHolder(null);
            var needsEnglish = es.Groups.SelectMany(p => p.Episodes).Any(e => TmdbMapper.IsGenericName(e.Name) || string.IsNullOrWhiteSpace(e.Overview));
            var (en, orig) = await OtherLanguagesAsync(origCode, needsEnglish, lang => tmdb.GetEpisodeGroupAsync(groupId, lang, c));
            return new GroupHolder(TmdbMapper.ToGroup(es, en, orig));
        }, ct);
        return holder.Group;
    }

    public async Task<PersonDetail?> GetPersonAsync(int id, CancellationToken ct = default)
    {
        var holder = await cache.GetOrCreateAsync($"tmdb:v1:person:{id}:{_opt.Language}", PersonTtl, async c =>
        {
            var p = await tmdb.GetPersonAsync(id, null, c);
            if (p is null) return new PersonHolder(null);
            // Muchas biografías no están traducidas: se completa con la de inglés.
            var en = string.IsNullOrWhiteSpace(p.Biography) ? await tmdb.GetPersonAsync(id, "en-US", c) : null;
            return new PersonHolder(PeopleMapper.ToPerson(p, en));
        }, ct);
        return holder.Person;
    }

    public async Task<Person?> EnsurePersonAsync(int tmdbId, CancellationToken ct = default)
    {
        var person = await db.People.FirstOrDefaultAsync(p => p.TmdbId == tmdbId, ct);
        if (person is not null && person.LastSyncedAt > Now - PersonTtl)
            return person;

        var detail = await GetPersonAsync(tmdbId, ct);
        if (detail is null) return person;

        if (person is null)
        {
            person = new Person { TmdbId = tmdbId };
            db.People.Add(person);
        }
        person.Name = Truncate(detail.Name, 200);
        person.ProfilePath = detail.ProfilePath;
        person.KnownForDepartment = detail.Department is null ? null : Truncate(detail.Department, 50);
        person.LastSyncedAt = Now;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Otro request creó la misma persona en paralelo (índice único): usar esa.
            db.ChangeTracker.Clear();
            person = await db.People.FirstAsync(p => p.TmdbId == tmdbId, ct);
        }
        return person;
    }

    public async Task<PersonCard?> FindActorAsync(string name, CancellationToken ct = default)
    {
        name = name.Trim();
        if (name.Length is 0 or > 100) return null;
        var key = $"tmdb:v1:search:actor:{_opt.Language}:{ApiCache.Hash(name.ToLowerInvariant())}";
        var holder = await cache.GetOrCreateAsync(key, SearchTtl, async c =>
        {
            var res = await tmdb.SearchPeopleAsync(name, c);
            // Solo actores: un nombre que en TMDB es de un director (o de nadie) no sirve.
            var actor = res.Results.FirstOrDefault(p => p.KnownForDepartment == "Acting");
            return new ActorHolder(actor is null ? null : PeopleMapper.ToCard(actor));
        }, ct);
        return holder.Actor;
    }

    public async Task<FullCredits?> GetFullCreditsAsync(TmdbType type, int id, CancellationToken ct = default)
    {
        var holder = await cache.GetOrCreateAsync($"tmdb:v1:{TmdbClient.Segment(type)}:{id}:credits:{_opt.Language}", DetailTtl, async c =>
        {
            var credits = await tmdb.GetCreditsAsync(type, id, c);
            return new FullCreditsHolder(credits is null ? null : PeopleMapper.ToFullCredits(credits));
        }, ct);
        return holder.Credits;
    }

    public async Task<(List<PersonCard> People, int TotalPages)> GetPopularPeopleAsync(int page, CancellationToken ct = default)
    {
        page = Math.Clamp(page, 1, 500);
        var res = await cache.GetOrCreateAsync($"tmdb:v1:person:popular:{_opt.Language}:{page}", HomeTtl, async c =>
        {
            var p = await tmdb.GetListAsync("person/popular", new Dictionary<string, string> { ["page"] = page.ToString() }, c);
            return new PeoplePage(p.Results.Select(PeopleMapper.ToCard).ToList(), Math.Clamp(p.TotalPages, 1, 500));
        }, ct);
        return (res.People, res.TotalPages);
    }

    public async Task<CollectionDetail?> GetCollectionAsync(int id, CancellationToken ct = default)
    {
        var holder = await cache.GetOrCreateAsync($"tmdb:v1:collection:{id}:{_opt.Language}", DetailTtl, async c =>
        {
            var col = await tmdb.GetCollectionAsync(id, c);
            if (col is null) return new CollectionHolder(null);
            var parts = col.Parts
                .Select(p => TmdbMapper.ToCard(p, TmdbType.Movie))
                .OrderBy(p => p.Year ?? 9999)
                .ToList();
            return new CollectionHolder(new CollectionDetail(col.Id, col.Name, string.IsNullOrWhiteSpace(col.Overview) ? null : col.Overview, col.PosterPath, col.BackdropPath, parts));
        }, ct);
        return holder.Collection;
    }

    public async Task<Gallery?> GetGalleryAsync(TmdbType type, int id, CancellationToken ct = default)
    {
        var holder = await cache.GetOrCreateAsync($"tmdb:v1:{TmdbClient.Segment(type)}:{id}:images", TimeSpan.FromDays(7), async c =>
        {
            var img = await tmdb.GetImagesAsync(type, id, c);
            if (img is null) return new GalleryHolder(null);
            static List<GalleryImage> Top(List<TmdbImage> list) => list
                .OrderByDescending(i => i.VoteAverage)
                .Take(60)
                .Select(i => new GalleryImage(i.FilePath, i.Width, i.Height))
                .ToList();
            return new GalleryHolder(new Gallery(Top(img.Backdrops), Top(img.Posters)));
        }, ct);
        return holder.Gallery;
    }

    /// <summary>
    /// Pide en inglés (respaldo de nombres) y en el idioma original (subtítulo) solo lo necesario:
    /// serie en inglés → un pedido que sirve para las dos cosas; serie en español → ninguno.
    /// </summary>
    private static async Task<(T? English, T? Original)> OtherLanguagesAsync<T>(string? origCode, bool needsEnglish, Func<string, Task<T?>> fetch)
        where T : class
    {
        if (origCode == "en-US")
        {
            var en = await fetch("en-US");
            return (en, en);
        }
        var english = needsEnglish ? await fetch("en-US") : null;
        var original = origCode is null ? null : await fetch(origCode);
        return (english, original);
    }

    public async Task<Episode> SyncEpisodeAsync(Title series, EpisodeSummary ep, CancellationToken ct = default)
    {
        var episode = await db.Episodes.FirstOrDefaultAsync(
            e => e.TitleId == series.Id && e.SeasonNumber == ep.Season && e.EpisodeNumber == ep.Number, ct);
        if (episode is not null && episode.LastSyncedAt > Now - DetailTtl)
            return episode;

        if (episode is null)
        {
            episode = new Episode { TitleId = series.Id, SeasonNumber = ep.Season, EpisodeNumber = ep.Number };
            db.Episodes.Add(episode);
        }
        episode.Name = Truncate(ep.Name, 300);
        episode.OriginalName = ep.OriginalName is null ? null : Truncate(ep.OriginalName, 300);
        episode.AirDate = ep.AirDate;
        episode.StillPath = ep.StillPath;
        episode.LastSyncedAt = Now;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            episode = await db.Episodes.FirstAsync(
                e => e.TitleId == series.Id && e.SeasonNumber == ep.Season && e.EpisodeNumber == ep.Number, ct);
        }
        return episode;
    }

    public async Task<Dictionary<int, Episode>> EnsureEpisodesAsync(Title series, IReadOnlyCollection<EpisodeSummary> episodes, CancellationToken ct = default)
    {
        var seasons = episodes.Select(e => e.Season).Distinct().ToList();
        var existing = await db.Episodes
            .Where(e => e.TitleId == series.Id && seasons.Contains(e.SeasonNumber))
            .ToListAsync(ct);
        var byKey = existing.ToDictionary(e => (e.SeasonNumber, e.EpisodeNumber));

        foreach (var ep in episodes.Where(e => !byKey.ContainsKey((e.Season, e.Number))))
        {
            var row = new Episode
            {
                TitleId = series.Id,
                SeasonNumber = ep.Season,
                EpisodeNumber = ep.Number,
                Name = Truncate(ep.Name, 300),
                OriginalName = ep.OriginalName is null ? null : Truncate(ep.OriginalName, 300),
                AirDate = ep.AirDate,
                StillPath = ep.StillPath,
                LastSyncedAt = Now,
            };
            db.Episodes.Add(row);
            byKey[(ep.Season, ep.Number)] = row;
        }
        await db.SaveChangesAsync(ct);
        return episodes.ToDictionary(e => e.Number, e => byKey[(e.Season, e.Number)]);
    }

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    private static List<TitleCard> Cards(TmdbPage page, TmdbType type, bool? forceAnime = null) =>
        page.Results.Take(CardsPerRow).Select(r => TmdbMapper.ToCard(r, type, forceAnime)).ToList();

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];

    private sealed record DetailHolder(TitleDetail? Detail);
    private sealed record SeasonHolder(SeasonDetail? Season);
    private sealed record CreditsHolder(EpisodeCredits? Credits);
    private sealed record GroupHolder(EpisodeGroupDetail? Group);
    private sealed record PersonHolder(PersonDetail? Person);
    private sealed record CollectionHolder(CollectionDetail? Collection);
    private sealed record GalleryHolder(Gallery? Gallery);
    private sealed record FullCreditsHolder(FullCredits? Credits);
    private sealed record PeoplePage(List<PersonCard> People, int TotalPages);
    private sealed record ActorHolder(PersonCard? Actor);
}
