using System.Globalization;
using Lab3.Web.Data;
using Lab3.Web.Services.Tmdb;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace Lab3.Web.Services.Catalog;

/// <summary>QuÃ© se explora: tipo de tÃ­tulo.</summary>
public enum ExploreKind { Pelicula, Serie, Anime }

/// <summary>
/// ParÃ¡metros de /explorar, ya validados. Viene de la URL:
/// /explorar?tipo=pelicula&lista=top&genero=28&genero=878&desde=1990&hasta=1999&min=7&votos=500&plataforma=8&idioma=en&orden=puntaje
/// </summary>
public sealed record ExploreQuery
{
    public ExploreKind Kind { get; init; } = ExploreKind.Pelicula;
    public string List { get; init; } = "popular";
    public List<int> Genres { get; init; } = [];
    public int? FromYear { get; init; }
    public int? ToYear { get; init; }
    public double? MinRating { get; init; }
    public int? MinVotes { get; init; }
    public List<int> Providers { get; init; } = [];
    public string? Language { get; init; }
    public int? MinRuntime { get; init; }
    public int? MaxRuntime { get; init; }
    public int? Keyword { get; init; }
    public string? Sort { get; init; }
    public int Page { get; init; } = 1;

    /// <summary>Con algÃºn filtro se usa /discover en lugar de la lista fija.</summary>
    public bool HasFilters =>
        Genres.Count > 0 || FromYear is not null || ToYear is not null || MinRating is not null || MinVotes is not null
        || Providers.Count > 0 || Language is not null || MinRuntime is not null || MaxRuntime is not null
        || Keyword is not null || Sort is not null;

    public TmdbType TmdbType => Kind == ExploreKind.Pelicula ? TmdbType.Movie : TmdbType.Tv;

    public string KindSlug => Kind switch { ExploreKind.Serie => "serie", ExploreKind.Anime => "anime", _ => "pelicula" };

    public static readonly string[] Sorts = ["popularidad", "puntaje", "estreno", "votos", "recaudacion", "titulo"];
    public static readonly string[] Languages = ["es", "en", "ja", "ko", "fr", "it", "de", "pt", "zh", "hi"];

    /// <summary>Lee y valida la URL: lo invÃ¡lido se ignora (nunca llega a TMDB).</summary>
    public static ExploreQuery Parse(IQueryCollection q)
    {
        static int? Int(StringValues v, int min, int max) =>
            int.TryParse(v.FirstOrDefault(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) && i >= min && i <= max ? i : null;
        static List<int> Ints(StringValues v, int max) =>
            v.SelectMany(s => (s ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
             .Select(s => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i : 0)
             .Where(i => i > 0 && i < 1_000_000).Distinct().Take(max).ToList();

        var kind = q["tipo"].FirstOrDefault() switch
        {
            "serie" => ExploreKind.Serie,
            "anime" => ExploreKind.Anime,
            _ => ExploreKind.Pelicula,
        };
        var list = q["lista"].FirstOrDefault() ?? "popular";
        if (!ListsFor(kind).Any(l => l.Key == list)) list = "popular";

        var maxYear = DateTime.UtcNow.Year + 5;
        var min = double.TryParse(q["min"].FirstOrDefault(), NumberStyles.Float, CultureInfo.InvariantCulture, out var m) && m is > 0 and <= 10 ? m : (double?)null;
        var lang = q["idioma"].FirstOrDefault();
        var sort = q["orden"].FirstOrDefault();

        return new ExploreQuery
        {
            Kind = kind,
            List = list,
            Genres = Ints(q["genero"], 10),
            FromYear = Int(q["desde"], 1870, maxYear),
            ToYear = Int(q["hasta"], 1870, maxYear),
            MinRating = min,
            MinVotes = Int(q["votos"], 1, 100_000),
            Providers = Ints(q["plataforma"], 10),
            Language = Languages.Contains(lang) ? lang : null,
            MinRuntime = Int(q["durmin"], 1, 600),
            MaxRuntime = Int(q["durmax"], 1, 600),
            Keyword = Int(q["keyword"], 1, 100_000_000),
            Sort = Sorts.Contains(sort) ? sort : null,
            Page = Int(q["pagina"], 1, 500) ?? 1,
        };
    }

    /// <summary>Query string normalizado (para links de paginaciÃ³n y como clave de cache).</summary>
    public string ToQueryString(int? page = null, bool includeList = true)
    {
        var parts = new List<string> { $"tipo={KindSlug}" };
        if (includeList && !HasFilters) parts.Add($"lista={List}");
        parts.AddRange(Genres.Select(g => $"genero={g}"));
        if (FromYear is { } f) parts.Add($"desde={f}");
        if (ToYear is { } t) parts.Add($"hasta={t}");
        if (MinRating is { } mr) parts.Add($"min={mr.ToString(CultureInfo.InvariantCulture)}");
        if (MinVotes is { } mv) parts.Add($"votos={mv}");
        parts.AddRange(Providers.Select(p => $"plataforma={p}"));
        if (Language is { } l) parts.Add($"idioma={l}");
        if (MinRuntime is { } a) parts.Add($"durmin={a}");
        if (MaxRuntime is { } b) parts.Add($"durmax={b}");
        if (Keyword is { } k) parts.Add($"keyword={k}");
        if (Sort is { } s) parts.Add($"orden={s}");
        var p2 = page ?? Page;
        if (p2 > 1) parts.Add($"pagina={p2}");
        return string.Join("&", parts);
    }

    /// <summary>Listas fijas disponibles por tipo (clave, nombre).</summary>
    public static IReadOnlyList<(string Key, string Label)> ListsFor(ExploreKind kind) => kind switch
    {
        ExploreKind.Pelicula =>
        [
            ("popular", "Populares"), ("top", "Top 100"), ("tendencias", "Tendencias"), ("tendencias-hoy", "Tendencias hoy"),
            ("cines", "En cines"), ("proximos", "PrÃ³ximos estrenos"), ("comunidad", "Top Lab3"),
        ],
        ExploreKind.Serie =>
        [
            ("popular", "Populares"), ("top", "Top 100"), ("tendencias", "Tendencias"), ("tendencias-hoy", "Tendencias hoy"),
            ("emision-hoy", "Se emiten hoy"), ("emision", "En emisiÃ³n"), ("comunidad", "Top Lab3"),
        ],
        _ =>
        [
            ("popular", "Populares"), ("top", "Top 100"), ("emision", "En emisiÃ³n"), ("peliculas", "PelÃ­culas de anime"),
            ("comunidad", "Top Lab3"),
        ],
    };

    /// <summary>Las listas "Top 100" se cortan en la pÃ¡gina 5 (20 por pÃ¡gina).</summary>
    public bool IsTopList => !HasFilters && List == "top";
}

public record ExploreResult(List<TitleCard> Items, int Page, int TotalPages);

public record ProviderOption(int Id, string Name, string? LogoPath);

public interface IExploreService
{
    Task<ExploreResult> GetAsync(ExploreQuery query, CancellationToken ct = default);
    Task<List<TmdbGenre>> GetGenresAsync(ExploreKind kind, CancellationToken ct = default);
    Task<List<ProviderOption>> GetProvidersAsync(ExploreKind kind, CancellationToken ct = default);
}

public sealed class ExploreService(ITmdbClient tmdb, ApiCache cache, IOptions<TmdbOptions> options, TimeProvider clock) : IExploreService
{
    private static readonly TimeSpan ListTtl = TimeSpan.FromHours(6);
    private static readonly TimeSpan MetaTtl = TimeSpan.FromDays(7);
    private readonly TmdbOptions _opt = options.Value;

    public async Task<ExploreResult> GetAsync(ExploreQuery query, CancellationToken ct = default)
    {
        var (path, parameters, maxPages) = BuildRequest(query, Lab3.Web.Infrastructure.Display.Today(clock), _opt.WatchRegion);
        var page = Math.Min(query.Page, maxPages);
        var forceAnime = query.Kind == ExploreKind.Anime ? true : (bool?)null;
        var type = path.Contains("movie") ? TmdbType.Movie : TmdbType.Tv;

        var key = $"tmdb:v2:explore:{_opt.Language}:{ApiCache.Hash(query.ToQueryString(page))}";
        return await cache.GetOrCreateAsync(key, ListTtl, async c =>
        {
            var withPage = new Dictionary<string, string>(parameters) { ["page"] = page.ToString(CultureInfo.InvariantCulture) };
            var res = await tmdb.GetListAsync(path, withPage, c);
            var items = res.Results
                .Where(r => r.MediaType is null or "movie" or "tv")
                .Select(r => TmdbMapper.ToCard(r, TmdbMapper.TypeOf(r) ?? type, forceAnime))
                .ToList();
            return new ExploreResult(items, Math.Max(1, res.Page), Math.Clamp(res.TotalPages, 1, maxPages));
        }, ct);
    }

    /// <summary>
    /// Traduce la consulta al endpoint de TMDB. PÃºblico y estÃ¡tico para poder testearlo.
    /// Devuelve tambiÃ©n el mÃ¡ximo de pÃ¡ginas (Top 100 = 5 pÃ¡ginas de 20).
    /// </summary>
    public static (string Path, Dictionary<string, string> Query, int MaxPages) BuildRequest(ExploreQuery q, DateOnly today, string region)
    {
        var p = new Dictionary<string, string>();
        var anime = q.Kind == ExploreKind.Anime;
        var seg = q.Kind == ExploreKind.Pelicula ? "movie" : "tv";

        if (!q.HasFilters)
        {
            switch (q.Kind, q.List)
            {
                case (ExploreKind.Pelicula or ExploreKind.Serie, "popular"): return ($"{seg}/popular", p, 500);
                case (ExploreKind.Pelicula or ExploreKind.Serie, "top"): return ($"{seg}/top_rated", p, 5);
                case (ExploreKind.Pelicula or ExploreKind.Serie, "tendencias"): return ($"trending/{seg}/week", p, 500);
                case (ExploreKind.Pelicula or ExploreKind.Serie, "tendencias-hoy"): return ($"trending/{seg}/day", p, 500);
                case (ExploreKind.Pelicula, "cines"):
                    p["region"] = region;
                    return ("movie/now_playing", p, 500);
                case (ExploreKind.Pelicula, "proximos"):
                    // No se usa movie/upcoming: incluye reestrenos (p. ej. "Duna" de 2021 antes de "Parte tres").
                    // AcÃ¡ solo entra lo que todavÃ­a no se estrenÃ³ en ningÃºn lado.
                    p["include_adult"] = "false";
                    p["primary_release_date.gte"] = today.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    p["sort_by"] = "popularity.desc";
                    return ("discover/movie", p, 500);
                case (ExploreKind.Serie, "emision-hoy"): return ("tv/airing_today", p, 500);
                case (ExploreKind.Serie, "emision"): return ("tv/on_the_air", p, 500);
                case (ExploreKind.Anime, "top"):
                    AddAnime(p);
                    p["sort_by"] = "vote_average.desc";
                    p["vote_count.gte"] = "200";
                    return ("discover/tv", p, 5);
                case (ExploreKind.Anime, "emision"):
                    AddAnime(p);
                    p["air_date.gte"] = today.AddDays(-7).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    p["air_date.lte"] = today.AddDays(7).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    p["sort_by"] = "popularity.desc";
                    return ("discover/tv", p, 500);
                case (ExploreKind.Anime, "peliculas"):
                    AddAnime(p);
                    p["sort_by"] = "popularity.desc";
                    return ("discover/movie", p, 500);
                case (ExploreKind.Anime, _):
                    AddAnime(p);
                    p["sort_by"] = "popularity.desc";
                    return ("discover/tv", p, 500);
            }
        }

        // Filtros â†’ /discover.
        var movie = q.Kind == ExploreKind.Pelicula;
        p["include_adult"] = "false";
        var genres = q.Genres.Select(g => g.ToString(CultureInfo.InvariantCulture)).ToList();
        if (anime && !q.Genres.Contains(16)) genres.Insert(0, TmdbClient.AnimeGenreId);
        if (genres.Count > 0) p["with_genres"] = string.Join(",", genres); // coma = todos los gÃ©neros (como IMDb)
        if (anime || q.Keyword is not null)
        {
            var keywords = new List<string>();
            if (anime) keywords.Add(TmdbClient.AnimeKeywordId);
            if (q.Keyword is { } k) keywords.Add(k.ToString(CultureInfo.InvariantCulture));
            p["with_keywords"] = string.Join(",", keywords);
        }

        var dateField = movie ? "primary_release_date" : "first_air_date";
        if (q.FromYear is { } from) p[$"{dateField}.gte"] = $"{from}-01-01";
        if (q.ToYear is { } to) p[$"{dateField}.lte"] = $"{to}-12-31";
        if (q.MinRating is { } min) p["vote_average.gte"] = min.ToString("0.#", CultureInfo.InvariantCulture);
        // Ordenar por puntaje sin mÃ­nimo de votos llena la lista de tÃ­tulos con 1 voto de 10.
        var minVotes = q.MinVotes ?? (q.Sort == "puntaje" || q.MinRating is not null ? 100 : null);
        if (minVotes is { } v) p["vote_count.gte"] = v.ToString(CultureInfo.InvariantCulture);
        if (q.Providers.Count > 0)
        {
            p["with_watch_providers"] = string.Join("|", q.Providers); // barra = cualquiera de las plataformas
            p["watch_region"] = region;
        }
        if (q.Language is { } lang) p["with_original_language"] = lang;
        if (q.MinRuntime is { } rmin) p["with_runtime.gte"] = rmin.ToString(CultureInfo.InvariantCulture);
        if (q.MaxRuntime is { } rmax) p["with_runtime.lte"] = rmax.ToString(CultureInfo.InvariantCulture);

        p["sort_by"] = q.Sort switch
        {
            "puntaje" => "vote_average.desc",
            "estreno" => movie ? "primary_release_date.desc" : "first_air_date.desc",
            "votos" => "vote_count.desc",
            "recaudacion" when movie => "revenue.desc",
            "titulo" => movie ? "title.asc" : "name.asc",
            _ => "popularity.desc",
        };
        // Por fecha de estreno: no mostrar lo que todavÃ­a no saliÃ³.
        if (q.Sort == "estreno" && !p.ContainsKey($"{dateField}.lte"))
            p[$"{dateField}.lte"] = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        return ($"discover/{(movie ? "movie" : "tv")}", p, 500);

        static void AddAnime(Dictionary<string, string> d)
        {
            d["with_genres"] = TmdbClient.AnimeGenreId;
            d["with_keywords"] = TmdbClient.AnimeKeywordId;
            d["include_adult"] = "false";
        }
    }

    public async Task<List<TmdbGenre>> GetGenresAsync(ExploreKind kind, CancellationToken ct = default)
    {
        var type = kind == ExploreKind.Pelicula ? TmdbType.Movie : TmdbType.Tv;
        var genres = await cache.GetOrCreateAsync($"tmdb:v1:genres:{TmdbClient.Segment(type)}:{_opt.Language}", MetaTtl,
            c => tmdb.GetGenresAsync(type, c), ct);
        // En anime el gÃ©nero AnimaciÃ³n ya va siempre.
        return kind == ExploreKind.Anime ? genres.Where(g => g.Id != 16).ToList() : genres;
    }

    public async Task<List<ProviderOption>> GetProvidersAsync(ExploreKind kind, CancellationToken ct = default)
    {
        var type = kind == ExploreKind.Pelicula ? TmdbType.Movie : TmdbType.Tv;
        return await cache.GetOrCreateAsync($"tmdb:v1:providers:{TmdbClient.Segment(type)}:{_opt.WatchRegion}", MetaTtl, async c =>
            (await tmdb.GetWatchProvidersAsync(type, _opt.WatchRegion, c))
                .OrderBy(pr => pr.DisplayPriority)
                .Take(18)
                .Select(pr => new ProviderOption(pr.ProviderId, pr.ProviderName, pr.LogoPath))
                .ToList(), ct);
    }
}
