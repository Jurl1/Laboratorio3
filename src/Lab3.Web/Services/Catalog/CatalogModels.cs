using Lab3.Web.Data;

namespace Lab3.Web.Services.Catalog;

// DTOs normalizados que usan los controllers y las vistas. Se guardan como JSON en ApiCache.

public record TitleCard(TmdbType Type, int TmdbId, string Name, int? Year, string? PosterPath, double VoteAverage, bool IsAnime);

public record CastMember(string Name, string? Character, string? ProfilePath, int? Id = null);

public record WatchProvider(string Name, string? LogoPath);

public record WatchProviders(string? Link, List<WatchProvider> Flatrate, List<WatchProvider> Rent, List<WatchProvider> Buy)
{
    public bool IsEmpty => Flatrate.Count == 0 && Rent.Count == 0 && Buy.Count == 0;
}

public record TitleDetail(
    TmdbType Type,
    int TmdbId,
    string Name,
    string? OriginalName,
    int? Year,
    /// <summary>Estreno (película) o primera emisión (serie). Null si TMDB no la tiene.</summary>
    DateOnly? ReleaseDate,
    string? Overview,
    string? Tagline,
    string? PosterPath,
    string? BackdropPath,
    List<string> Genres,
    int? RuntimeMinutes,
    int? Seasons,
    string? ImdbId,
    string? TrailerKey,
    double VoteAverage,
    int VoteCount,
    bool IsAnime,
    List<CastMember> Cast,
    WatchProviders? Providers,
    List<TitleCard> Similar,
    /// <summary>Solo series. Vacío para películas.</summary>
    List<SeasonSummary> SeasonList,
    /// <summary>Idioma original (ISO 639-1, ej: "ja"). Para pedir los nombres originales de los episodios.</summary>
    string? OriginalLanguage = null,
    /// <summary>Solo series: próximo episodio a emitirse.</summary>
    EpisodeSummary? NextEpisode = null,
    /// <summary>Ficha técnica (clasificación, presupuesto, productoras, saga, keywords…).</summary>
    TitleFacts? Facts = null);

public record KeywordRef(int Id, string Name);

public record CollectionRef(int Id, string Name, string? PosterPath, string? BackdropPath);

public record TitleFacts(
    string? Certification,
    string? Status,
    long? Budget,
    long? Revenue,
    List<string> Companies,
    List<string> Creators,
    List<string> Countries,
    List<string> Languages,
    CollectionRef? Collection,
    List<KeywordRef> Keywords);

public record CollectionDetail(int Id, string Name, string? Overview, string? PosterPath, string? BackdropPath, List<TitleCard> Parts);

public record GalleryImage(string Path, int Width, int Height);

public record Gallery(List<GalleryImage> Backdrops, List<GalleryImage> Posters);

public record SeasonSummary(int Number, string Name, int EpisodeCount, DateOnly? AirDate, string? PosterPath);

public record EpisodeSummary(
    int Season,
    int Number,
    string Name,
    string? Overview,
    DateOnly? AirDate,
    string? StillPath,
    int? RuntimeMinutes,
    double VoteAverage,
    int VoteCount,
    /// <summary>Nombre en el idioma original de la serie (subtítulo). Null si es igual al título o no hay.</summary>
    string? OriginalName = null);

public record SeasonDetail(
    int TvId,
    int Number,
    string Name,
    string? Overview,
    DateOnly? AirDate,
    string? PosterPath,
    List<EpisodeSummary> Episodes)
{
    /// <summary>"1995–2026" o "1996": desde el primer hasta el último episodio emitido.</summary>
    public string? Years
    {
        get
        {
            var dates = Episodes.Select(e => e.AirDate).Where(d => d is not null).Select(d => d!.Value.Year).ToList();
            if (dates.Count == 0) return AirDate?.Year.ToString();
            var (from, to) = (dates.Min(), dates.Max());
            return from == to ? $"{from}" : $"{from}–{to}";
        }
    }
}

/// <summary>Equipo e invitados de un episodio.</summary>
public record EpisodeCredits(List<string> Directors, List<string> Writers, List<CastMember> GuestStars);

/// <summary>Orden alternativo de episodios de TMDB (por año, arcos, DVD…).</summary>
public record EpisodeGroupInfo(string Id, string Name, string? Description, string TypeLabel, int PartCount, int EpisodeCount);

public record EpisodeGroupPart(string Name, int Order, List<EpisodeSummary> Episodes);

public record EpisodeGroupDetail(string Id, string Name, string? Description, List<EpisodeGroupPart> Parts);

public record HomeLists(List<TitleCard> TrendingMovies, List<TitleCard> TrendingTv, List<TitleCard> Anime);

public record SearchResults(List<TitleCard> Items, int Page, int TotalPages, List<PersonCard>? People = null);

// ---------- Personas ----------

public record PersonCard(int Id, string Name, string? ProfilePath, string? Department, string? KnownFor);

/// <summary>Un título en la filmografía de una persona.</summary>
public record PersonCredit(TitleCard Card, string? Role, int? EpisodeCount);

public record PersonDetail(
    int Id,
    string Name,
    string? Biography,
    DateOnly? Birthday,
    DateOnly? Deathday,
    string? PlaceOfBirth,
    string? ProfilePath,
    string? Department,
    string? ImdbId,
    List<TitleCard> KnownFor,
    List<PersonCredit> Acting,
    /// <summary>Equipo agrupado por departamento (Dirección, Guion…).</summary>
    List<CreditGroup<PersonCredit>> Crew);

public record CreditGroup<T>(string Department, List<T> Items);

/// <summary>Una persona en el reparto o equipo completo de un título.</summary>
public record CreditPerson(int Id, string Name, string? ProfilePath, string? Role, int? EpisodeCount);

public record FullCredits(List<CreditPerson> Cast, List<CreditGroup<CreditPerson>> Crew);
