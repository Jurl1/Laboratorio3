using System.Globalization;
using Lab3.Web.Data;
using Lab3.Web.Services.Tmdb;

namespace Lab3.Web.Services.Catalog;

/// <summary>Convierte respuestas crudas de TMDB a los DTOs del sitio.</summary>
public static partial class TmdbMapper
{
    private const int AnimationGenre = 16;
    private const int AnimeKeyword = 210024;

    /// <summary>
    /// Regla de PLAN.md §6 para el detalle: género 16 y (keyword 210024 o origen JP).
    /// </summary>
    public static bool IsAnimeDetail(TmdbItem item)
    {
        var genres = item.Genres?.Select(g => g.Id) ?? item.GenreIds ?? [];
        if (!genres.Contains(AnimationGenre)) return false;

        var keywords = item.Keywords?.Keywords ?? item.Keywords?.Results ?? [];
        return keywords.Any(k => k.Id == AnimeKeyword) || IsJapanese(item);
    }

    /// <summary>
    /// En listados no vienen keywords: género 16 y origen JP (o idioma original japonés).
    /// </summary>
    public static bool IsAnimeListItem(TmdbItem item) =>
        (item.GenreIds ?? []).Contains(AnimationGenre) && IsJapanese(item);

    private static bool IsJapanese(TmdbItem item) =>
        (item.OriginCountry?.Contains("JP") ?? false) || item.OriginalLanguage == "ja";

    /// <summary>Tipo de un resultado de /search/multi. Null para personas u otros.</summary>
    public static TmdbType? TypeOf(TmdbItem item) => item.MediaType switch
    {
        "movie" => TmdbType.Movie,
        "tv" => TmdbType.Tv,
        _ => null,
    };

    public static TitleCard ToCard(TmdbItem item, TmdbType type, bool? forceAnime = null) => new(
        type,
        item.Id,
        NameOf(item, type),
        YearOf(type == TmdbType.Movie ? item.ReleaseDate : item.FirstAirDate),
        item.PosterPath,
        Math.Round(item.VoteAverage, 1),
        forceAnime ?? IsAnimeListItem(item));

    public static TitleDetail ToDetail(TmdbItem item, TmdbType type, string watchRegion)
    {
        var providers = item.WatchProviders?.Results.GetValueOrDefault(watchRegion);

        return new TitleDetail(
            type,
            item.Id,
            NameOf(item, type),
            type == TmdbType.Movie ? item.OriginalTitle : item.OriginalName,
            YearOf(type == TmdbType.Movie ? item.ReleaseDate : item.FirstAirDate),
            DateOf(type == TmdbType.Movie ? item.ReleaseDate : item.FirstAirDate),
            NullIfEmpty(item.Overview),
            NullIfEmpty(item.Tagline),
            item.PosterPath,
            item.BackdropPath,
            item.Genres?.Select(g => g.Name).ToList() ?? [],
            type == TmdbType.Movie ? item.Runtime : item.EpisodeRunTime?.FirstOrDefault(),
            type == TmdbType.Tv ? item.NumberOfSeasons : null,
            NullIfEmpty(item.ImdbId) ?? NullIfEmpty(item.ExternalIds?.ImdbId),
            PickTrailer(item.Videos),
            Math.Round(item.VoteAverage, 1),
            item.VoteCount,
            IsAnimeDetail(item),
            item.Credits?.Cast.OrderBy(c => c.Order).Take(12)
                .Select(c => new CastMember(c.Name, NullIfEmpty(c.Character), c.ProfilePath, c.Id > 0 ? c.Id : null)).ToList() ?? [],
            providers is null ? null : new WatchProviders(
                providers.Link,
                MapProviders(providers.Flatrate),
                MapProviders(providers.Rent),
                MapProviders(providers.Buy)),
            Related(item, type),
            type == TmdbType.Tv ? Seasons(item) : [],
            NullIfEmpty(item.OriginalLanguage),
            item.NextEpisodeToAir is { } next ? ToEpisode(next, null, null) : null,
            FactsMapper.ToFacts(item, type, watchRegion));
    }

    /// <summary>Temporadas en orden; los "Especiales" (temporada 0) al final.</summary>
    public static List<SeasonSummary> Seasons(TmdbItem item) =>
        item.Seasons?
            .Where(s => s.EpisodeCount > 0)
            .OrderBy(s => s.SeasonNumber == 0 ? int.MaxValue : s.SeasonNumber)
            .Select(s => new SeasonSummary(
                s.SeasonNumber,
                NullIfEmpty(s.Name) ?? SeasonName(s.SeasonNumber),
                s.EpisodeCount,
                DateOf(s.AirDate),
                s.PosterPath))
            .ToList() ?? [];

    /// <summary>
    /// Arma la temporada combinando idiomas:
    /// <paramref name="s"/> en español, <paramref name="english"/> de respaldo para nombres genéricos
    /// ("Episodio 3") o sinopsis vacías, y <paramref name="original"/> para el subtítulo.
    /// </summary>
    public static SeasonDetail ToSeason(TmdbSeason s, int tvId, TmdbSeason? english = null, TmdbSeason? original = null)
    {
        var en = Index(english?.Episodes);
        var orig = Index(original?.Episodes);
        return new SeasonDetail(
            tvId,
            s.SeasonNumber,
            NullIfEmpty(s.Name) ?? SeasonName(s.SeasonNumber),
            NullIfEmpty(s.Overview) ?? NullIfEmpty(english?.Overview),
            DateOf(s.AirDate),
            s.PosterPath,
            s.Episodes
                .OrderBy(e => e.EpisodeNumber)
                .Select(e => ToEpisode(e, en.GetValueOrDefault((e.SeasonNumber, e.EpisodeNumber)), orig.GetValueOrDefault((e.SeasonNumber, e.EpisodeNumber))))
                .ToList());
    }

    /// <summary>Un episodio con título en español (o inglés) y subtítulo en el idioma original.</summary>
    public static EpisodeSummary ToEpisode(TmdbEpisode es, TmdbEpisode? en, TmdbEpisode? orig)
    {
        var name = Meaningful(es.Name) ?? Meaningful(en?.Name) ?? $"Episodio {es.EpisodeNumber}";
        var originalName = Meaningful(orig?.Name);
        if (originalName is not null && string.Equals(originalName, name, StringComparison.OrdinalIgnoreCase))
            originalName = null;

        return new EpisodeSummary(
            es.SeasonNumber,
            es.EpisodeNumber,
            name,
            NullIfEmpty(es.Overview) ?? NullIfEmpty(en?.Overview),
            DateOf(es.AirDate),
            NullIfEmpty(es.StillPath) ?? NullIfEmpty(en?.StillPath),
            es.Runtime is > 0 ? es.Runtime : null,
            Math.Round(es.VoteAverage, 1),
            es.VoteCount,
            originalName);
    }

    /// <summary>True si algún episodio necesita el respaldo en inglés (nombre genérico o sin sinopsis).</summary>
    public static bool NeedsEnglish(TmdbSeason s) =>
        s.Episodes.Any(e => Meaningful(e.Name) is null || string.IsNullOrWhiteSpace(e.Overview));

    /// <summary>"Episodio 12", "Episode 12", "Capítulo 12" o vacío no cuentan como nombre real.</summary>
    public static bool IsGenericName(string? name) =>
        string.IsNullOrWhiteSpace(name) || GenericName().IsMatch(name.Trim());

    private static string? Meaningful(string? name) => IsGenericName(name) ? null : name!.Trim();

    private static Dictionary<(int, int), TmdbEpisode> Index(IEnumerable<TmdbEpisode>? episodes) =>
        episodes?.GroupBy(e => (e.SeasonNumber, e.EpisodeNumber)).ToDictionary(g => g.Key, g => g.First()) ?? [];

    [System.Text.RegularExpressions.GeneratedRegex(@"^(Episodio|Episode|Capítulo|Capitulo|Épisode|Folge|Episodio n\.?º?)\s*#?\d+$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex GenericName();

    public static EpisodeCredits ToCredits(TmdbEpisode e) => new(
        e.Crew?.Where(c => c.Job == "Director").Select(c => c.Name).Distinct().ToList() ?? [],
        e.Crew?.Where(c => c.Job is "Writer" or "Screenplay" or "Teleplay" or "Story").Select(c => c.Name).Distinct().ToList() ?? [],
        e.GuestStars?.OrderBy(g => g.Order).Take(12).Select(g => new CastMember(g.Name, NullIfEmpty(g.Character), g.ProfilePath, g.Id > 0 ? g.Id : null)).ToList() ?? []);

    public static EpisodeGroupInfo ToGroupInfo(TmdbEpisodeGroupInfo g) =>
        new(g.Id, g.Name, NullIfEmpty(g.Description), GroupTypeLabel(g.Type), g.GroupCount, g.EpisodeCount);

    public static EpisodeGroupDetail ToGroup(TmdbEpisodeGroup g, TmdbEpisodeGroup? english = null, TmdbEpisodeGroup? original = null)
    {
        var en = Index(english?.Groups.SelectMany(p => p.Episodes));
        var orig = Index(original?.Groups.SelectMany(p => p.Episodes));
        return new EpisodeGroupDetail(
            g.Id,
            g.Name,
            NullIfEmpty(g.Description),
            g.Groups.OrderBy(p => p.Order).Select(p => new EpisodeGroupPart(
                p.Name,
                p.Order,
                p.Episodes.Select(e => ToEpisode(e, en.GetValueOrDefault((e.SeasonNumber, e.EpisodeNumber)), orig.GetValueOrDefault((e.SeasonNumber, e.EpisodeNumber)))).ToList()))
            .ToList());
    }

    /// <summary>Tipos de episode group de TMDB.</summary>
    public static string GroupTypeLabel(int type) => type switch
    {
        1 => "Fecha de emisión",
        2 => "Absoluto",
        3 => "DVD",
        4 => "Digital",
        5 => "Arcos",
        6 => "Producción",
        7 => "TV",
        _ => "Otro",
    };

    /// <summary>Código de idioma de TMDB para el idioma original ("ja" → "ja-JP"). Null si es español.</summary>
    public static string? OriginalLanguageCode(string? iso639) => iso639 switch
    {
        null or "" or "es" => null,
        "en" => "en-US",
        "ja" => "ja-JP",
        "ko" => "ko-KR",
        "zh" => "zh-CN",
        "pt" => "pt-BR",
        "fr" => "fr-FR",
        "de" => "de-DE",
        "it" => "it-IT",
        _ => iso639,
    };

    public static string SeasonName(int number) => number == 0 ? "Especiales" : $"Temporada {number}";

    /// <summary>
    /// Títulos relacionados: primero "recommendations" (lo que ve la gente que vio este título),
    /// y si TMDB no tiene, "similar". Sin pósters ni el propio título.
    /// </summary>
    public static List<TitleCard> Related(TmdbItem item, TmdbType type)
    {
        static List<TmdbItem> Usable(TmdbPage? page, int selfId) =>
            page?.Results.Where(r => !string.IsNullOrEmpty(r.PosterPath) && r.Id != selfId).ToList() ?? [];

        var list = Usable(item.Recommendations, item.Id);
        if (list.Count == 0) list = Usable(item.Similar, item.Id);
        return list.Take(12).Select(r => ToCard(r, TypeOf(r) ?? type)).ToList();
    }

    /// <summary>
    /// Del campo videos: site=YouTube y type=Trailer. Prioriza oficiales y en español.
    /// </summary>
    public static string? PickTrailer(TmdbVideos? videos) =>
        videos?.Results
            .Where(v => v.Site == "YouTube" && v.Type == "Trailer" && !string.IsNullOrWhiteSpace(v.Key))
            .OrderByDescending(v => v.Language == "es")
            .ThenByDescending(v => v.Official)
            .Select(v => v.Key)
            .FirstOrDefault();

    public static DateOnly? DateOf(string? date) =>
        DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    public static int? YearOf(string? date) =>
        date is { Length: >= 4 } && int.TryParse(date.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var y) ? y : null;

    private static string NameOf(TmdbItem item, TmdbType type) =>
        (type == TmdbType.Movie ? item.Title ?? item.OriginalTitle : item.Name ?? item.OriginalName) ?? "(sin título)";

    private static List<WatchProvider> MapProviders(List<TmdbProvider>? list) =>
        list?.OrderBy(p => p.DisplayPriority).Select(p => new WatchProvider(p.ProviderName, p.LogoPath)).ToList() ?? [];

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
}
