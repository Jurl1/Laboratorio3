using System.Text.Json.Serialization;

namespace Lab3.Web.Services.Tmdb;

// Respuestas crudas de TMDB (API v3). Se deserializan con snake_case.
// Un mismo TmdbItem sirve para películas y series: los campos que no aplican quedan en null.

public sealed class TmdbPage
{
    public List<TmdbItem> Results { get; set; } = [];
    public int Page { get; set; }
    public int TotalPages { get; set; }
    public int TotalResults { get; set; }
}

public sealed class TmdbItem
{
    public int Id { get; set; }
    public string? MediaType { get; set; }

    // Película: title / original_title / release_date. Serie: name / original_name / first_air_date.
    public string? Title { get; set; }
    public string? Name { get; set; }
    public string? OriginalTitle { get; set; }
    public string? OriginalName { get; set; }
    public string? ReleaseDate { get; set; }
    public string? FirstAirDate { get; set; }

    public string? Overview { get; set; }
    public string? Tagline { get; set; }
    public string? PosterPath { get; set; }
    public string? BackdropPath { get; set; }
    public List<int>? GenreIds { get; set; }
    public List<TmdbGenre>? Genres { get; set; }
    public List<string>? OriginCountry { get; set; }
    public string? OriginalLanguage { get; set; }
    public double VoteAverage { get; set; }
    public int VoteCount { get; set; }
    public double Popularity { get; set; }

    // Personas (search/multi, person/popular).
    public string? ProfilePath { get; set; }
    public string? KnownForDepartment { get; set; }
    public List<TmdbItem>? KnownFor { get; set; }

    // Créditos de una persona (combined_credits).
    public string? Character { get; set; }
    public string? Job { get; set; }
    public string? Department { get; set; }
    public int? EpisodeCount { get; set; }
    /// <summary>Posición en el reparto (0 = protagonista). Filtra cameos en las novedades (PLAN-3 fase 21).</summary>
    public int? Order { get; set; }

    // Solo detalle.
    public int? Runtime { get; set; }
    public List<int>? EpisodeRunTime { get; set; }
    public int? NumberOfSeasons { get; set; }
    /// <summary>Solo series: resumen de cada temporada (sin episodios).</summary>
    public List<TmdbSeasonSummary>? Seasons { get; set; }
    /// <summary>Solo series: el próximo episodio a emitirse (null si no hay).</summary>
    public TmdbEpisode? NextEpisodeToAir { get; set; }

    // Ficha técnica.
    public string? Status { get; set; }
    public long Budget { get; set; }
    public long Revenue { get; set; }
    public List<TmdbNamed>? ProductionCompanies { get; set; }
    public List<TmdbNamed>? Networks { get; set; }
    public List<TmdbNamed>? CreatedBy { get; set; }
    public List<TmdbCountry>? ProductionCountries { get; set; }
    public List<TmdbSpokenLanguage>? SpokenLanguages { get; set; }
    public TmdbCollectionRef? BelongsToCollection { get; set; }
    /// <summary>Películas: append release_dates (clasificación por país).</summary>
    public TmdbReleaseDates? ReleaseDates { get; set; }
    /// <summary>Series: append content_ratings.</summary>
    public TmdbContentRatings? ContentRatings { get; set; }
    public string? ImdbId { get; set; }

    // append_to_response
    public TmdbVideos? Videos { get; set; }
    public TmdbCredits? Credits { get; set; }
    [JsonPropertyName("watch/providers")]
    public TmdbWatchProviders? WatchProviders { get; set; }
    /// <summary>Basado en lo que ven los usuarios: mucho mejor que "similar".</summary>
    public TmdbPage? Recommendations { get; set; }
    /// <summary>Solo compara géneros y keywords: se usa de respaldo.</summary>
    public TmdbPage? Similar { get; set; }
    public TmdbExternalIds? ExternalIds { get; set; }
    public TmdbKeywords? Keywords { get; set; }
}

public sealed class TmdbGenre
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
}

public sealed class TmdbVideos
{
    public List<TmdbVideo> Results { get; set; } = [];
}

public sealed class TmdbVideo
{
    public string Key { get; set; } = "";
    public string Site { get; set; } = "";
    public string Type { get; set; } = "";
    public bool Official { get; set; }
    [JsonPropertyName("iso_639_1")]
    public string? Language { get; set; }
}

public sealed class TmdbCredits
{
    public List<TmdbCast> Cast { get; set; } = [];
    public List<TmdbCrew> Crew { get; set; } = [];
}

public sealed class TmdbCast
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Solo aggregate_credits (series): personajes con cantidad de episodios.</summary>
    public List<TmdbRole>? Roles { get; set; }
    public int TotalEpisodeCount { get; set; }
    public string? Character { get; set; }
    public string? ProfilePath { get; set; }
    public int Order { get; set; }
}

public sealed class TmdbWatchProviders
{
    public Dictionary<string, TmdbCountryProviders> Results { get; set; } = [];
}

public sealed class TmdbCountryProviders
{
    public string? Link { get; set; }
    public List<TmdbProvider>? Flatrate { get; set; }
    public List<TmdbProvider>? Rent { get; set; }
    public List<TmdbProvider>? Buy { get; set; }
}

public sealed class TmdbProvider
{
    public int ProviderId { get; set; }
    public string ProviderName { get; set; } = "";
    public string? LogoPath { get; set; }
    public int DisplayPriority { get; set; }
}

public sealed class TmdbExternalIds
{
    public string? ImdbId { get; set; }
}

public sealed class TmdbKeywords
{
    // Películas devuelven "keywords", series devuelven "results".
    public List<TmdbGenre>? Keywords { get; set; }
    public List<TmdbGenre>? Results { get; set; }
}

public sealed class TmdbSeasonSummary
{
    public int SeasonNumber { get; set; }
    public string? Name { get; set; }
    public int EpisodeCount { get; set; }
    public string? AirDate { get; set; }
    public string? PosterPath { get; set; }
}

/// <summary>GET /tv/{id}/season/{n}: la temporada con todos sus episodios.</summary>
public sealed class TmdbSeason
{
    public int SeasonNumber { get; set; }
    public string? Name { get; set; }
    public string? Overview { get; set; }
    public string? AirDate { get; set; }
    public string? PosterPath { get; set; }
    public List<TmdbEpisode> Episodes { get; set; } = [];
}

public sealed class TmdbEpisode
{
    public int SeasonNumber { get; set; }
    public int EpisodeNumber { get; set; }
    public string? Name { get; set; }
    public string? Overview { get; set; }
    public string? AirDate { get; set; }
    public string? StillPath { get; set; }
    public int? Runtime { get; set; }
    public double VoteAverage { get; set; }
    public int VoteCount { get; set; }

    // Solo en /tv/{id}/season/{s}/episode/{e}.
    public List<TmdbCrew>? Crew { get; set; }
    public List<TmdbCast>? GuestStars { get; set; }
}

public sealed class TmdbCrew
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? Job { get; set; }
    public string? Department { get; set; }
    public string? ProfilePath { get; set; }
    /// <summary>Solo aggregate_credits (series).</summary>
    public List<TmdbJob>? Jobs { get; set; }
    public int TotalEpisodeCount { get; set; }
}

public sealed class TmdbRole
{
    public string? Character { get; set; }
    public int EpisodeCount { get; set; }
}

public sealed class TmdbJob
{
    public string? Job { get; set; }
    public int EpisodeCount { get; set; }
}

/// <summary>GET /person/{id}?append_to_response=combined_credits,external_ids</summary>
public sealed class TmdbPerson
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? Biography { get; set; }
    public string? Birthday { get; set; }
    public string? Deathday { get; set; }
    public string? PlaceOfBirth { get; set; }
    public string? ProfilePath { get; set; }
    public string? KnownForDepartment { get; set; }
    public string? ImdbId { get; set; }
    public TmdbPersonCredits? CombinedCredits { get; set; }
}

public sealed class TmdbPersonCredits
{
    public List<TmdbItem> Cast { get; set; } = [];
    public List<TmdbItem> Crew { get; set; } = [];
}

/// <summary>GET /tv/{id}/episode_groups: órdenes alternativos (por año, arcos, DVD…).</summary>
public sealed class TmdbEpisodeGroupList
{
    public List<TmdbEpisodeGroupInfo> Results { get; set; } = [];
}

public sealed class TmdbEpisodeGroupInfo
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public int Type { get; set; }
    public int GroupCount { get; set; }
    public int EpisodeCount { get; set; }
}

/// <summary>GET /tv/episode_group/{id}: las partes del grupo con sus episodios.</summary>
public sealed class TmdbEpisodeGroup
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public List<TmdbEpisodeGroupPart> Groups { get; set; } = [];
}

public sealed class TmdbEpisodeGroupPart
{
    public string Name { get; set; } = "";
    public int Order { get; set; }
    public List<TmdbEpisode> Episodes { get; set; } = [];
}

public sealed class TmdbGenreList
{
    public List<TmdbGenre> Genres { get; set; } = [];
}

public sealed class TmdbProviderList
{
    public List<TmdbProvider> Results { get; set; } = [];
}

public sealed class TmdbNamed
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
}

public sealed class TmdbCountry
{
    [JsonPropertyName("iso_3166_1")]
    public string Iso { get; set; } = "";
    public string Name { get; set; } = "";
}

public sealed class TmdbSpokenLanguage
{
    [JsonPropertyName("iso_639_1")]
    public string Iso { get; set; } = "";
    public string? EnglishName { get; set; }
    public string? Name { get; set; }
}

public sealed class TmdbCollectionRef
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? PosterPath { get; set; }
    public string? BackdropPath { get; set; }
}

public sealed class TmdbReleaseDates
{
    public List<TmdbCountryReleases> Results { get; set; } = [];
}

public sealed class TmdbCountryReleases
{
    [JsonPropertyName("iso_3166_1")]
    public string Iso { get; set; } = "";
    public List<TmdbRelease> ReleaseDates { get; set; } = [];
}

public sealed class TmdbRelease
{
    public string? Certification { get; set; }
    public int Type { get; set; }
}

public sealed class TmdbContentRatings
{
    public List<TmdbContentRating> Results { get; set; } = [];
}

public sealed class TmdbContentRating
{
    [JsonPropertyName("iso_3166_1")]
    public string Iso { get; set; } = "";
    public string? Rating { get; set; }
}

/// <summary>GET /collection/{id}: una saga con todas sus películas.</summary>
public sealed class TmdbCollection
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? Overview { get; set; }
    public string? PosterPath { get; set; }
    public string? BackdropPath { get; set; }
    public List<TmdbItem> Parts { get; set; } = [];
}

/// <summary>GET /{tipo}/{id}/images</summary>
public sealed class TmdbImages
{
    public List<TmdbImage> Backdrops { get; set; } = [];
    public List<TmdbImage> Posters { get; set; } = [];
}

public sealed class TmdbImage
{
    public string FilePath { get; set; } = "";
    public int Width { get; set; }
    public int Height { get; set; }
    public double VoteAverage { get; set; }
}
