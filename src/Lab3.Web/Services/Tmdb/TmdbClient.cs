using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Lab3.Web.Data;
using Microsoft.Extensions.Options;

namespace Lab3.Web.Services.Tmdb;

public sealed class TmdbOptions
{
    /// <summary>API Read Access Token (v4 bearer). Variable de entorno: Tmdb__ReadAccessToken.</summary>
    public string? ReadAccessToken { get; set; }
    public string Language { get; set; } = "es-MX";
    /// <summary>País para "Dónde ver".</summary>
    public string WatchRegion { get; set; } = "AR";
}

public interface ITmdbClient
{
    Task<TmdbPage> GetTrendingAsync(TmdbType type, CancellationToken ct = default);
    Task<TmdbPage> DiscoverAnimeAsync(TmdbType type, CancellationToken ct = default);
    Task<TmdbPage> SearchMultiAsync(string query, int page, CancellationToken ct = default);
    /// <summary>Devuelve null si TMDB responde 404.</summary>
    Task<TmdbItem?> GetDetailAsync(TmdbType type, int id, CancellationToken ct = default);
    /// <summary>Temporada de una serie con sus episodios. Null si no existe. Sin idioma: el configurado.</summary>
    Task<TmdbSeason?> GetSeasonAsync(int tvId, int season, string? language = null, CancellationToken ct = default);
    /// <summary>Un episodio con equipo (director, guion) e invitados.</summary>
    Task<TmdbEpisode?> GetEpisodeAsync(int tvId, int season, int episode, CancellationToken ct = default);
    Task<TmdbEpisodeGroupList> GetEpisodeGroupsAsync(int tvId, CancellationToken ct = default);
    Task<TmdbEpisodeGroup?> GetEpisodeGroupAsync(string groupId, string? language = null, CancellationToken ct = default);

    /// <summary>
    /// Listas y discover: <paramref name="path"/> relativo (ej: "movie/popular", "discover/tv") y sus parámetros.
    /// El idioma se agrega solo.
    /// </summary>
    Task<TmdbPage> GetListAsync(string path, IReadOnlyDictionary<string, string> query, CancellationToken ct = default);
    Task<List<TmdbGenre>> GetGenresAsync(TmdbType type, CancellationToken ct = default);
    /// <summary>Plataformas disponibles en un país (ej: AR), ordenadas por relevancia.</summary>
    Task<List<TmdbProvider>> GetWatchProvidersAsync(TmdbType type, string region, CancellationToken ct = default);

    /// <summary>Persona con filmografía (combined_credits). Null si no existe.</summary>
    Task<TmdbPerson?> GetPersonAsync(int id, string? language = null, CancellationToken ct = default);
    /// <summary>GET /search/person: para confirmar en TMDB los nombres que sugiere Gemini (PLAN-3 fase 22).</summary>
    Task<TmdbPage> SearchPeopleAsync(string query, CancellationToken ct = default);
    /// <summary>Reparto y equipo completos. Series: aggregate_credits (todas las temporadas).</summary>
    Task<TmdbCredits?> GetCreditsAsync(TmdbType type, int id, CancellationToken ct = default);
    Task<TmdbCollection?> GetCollectionAsync(int id, CancellationToken ct = default);
    Task<TmdbImages?> GetImagesAsync(TmdbType type, int id, CancellationToken ct = default);
    /// <summary>Busca un título por su ID de IMDb (tt…). Null si TMDB no lo tiene.</summary>
    Task<TmdbFindResult?> FindByImdbIdAsync(string imdbId, CancellationToken ct = default);
}

public sealed record TmdbFindResult(TmdbType Type, int TmdbId);

public sealed class TmdbFindResponse
{
    public List<TmdbItem> MovieResults { get; set; } = [];
    public List<TmdbItem> TvResults { get; set; } = [];
}

/// <summary>El catálogo no se puede consultar (falta el token o TMDB falló).</summary>
public sealed class CatalogUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

public sealed class TmdbClient(HttpClient http, IOptions<TmdbOptions> options, ILogger<TmdbClient> logger) : ITmdbClient
{
    public const string AnimeGenreId = "16";
    public const string AnimeKeywordId = "210024";

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
    private readonly TmdbOptions _opt = options.Value;

    public Task<TmdbPage> GetTrendingAsync(TmdbType type, CancellationToken ct = default) =>
        GetPageAsync($"trending/{Segment(type)}/week?language={_opt.Language}", ct);

    public Task<TmdbPage> DiscoverAnimeAsync(TmdbType type, CancellationToken ct = default) =>
        GetPageAsync($"discover/{Segment(type)}?with_genres={AnimeGenreId}&with_keywords={AnimeKeywordId}" +
                     $"&sort_by=popularity.desc&include_adult=false&language={_opt.Language}", ct);

    public Task<TmdbPage> SearchMultiAsync(string query, int page, CancellationToken ct = default) =>
        GetPageAsync($"search/multi?query={Uri.EscapeDataString(query)}&page={page}&include_adult=false&language={_opt.Language}", ct);

    public async Task<TmdbItem?> GetDetailAsync(TmdbType type, int id, CancellationToken ct = default)
    {
        // Clasificación por edad: release_dates en películas, content_ratings en series.
        var ratings = type == TmdbType.Movie ? "release_dates" : "content_ratings";
        var url = $"{Segment(type)}/{id}?language={_opt.Language}" +
                  $"&append_to_response=videos,credits,watch/providers,recommendations,similar,external_ids,keywords,{ratings}" +
                  "&include_video_language=es,en,null";
        return await GetAsync<TmdbItem>(url, ct, allowNotFound: true);
    }

    public Task<TmdbSeason?> GetSeasonAsync(int tvId, int season, string? language = null, CancellationToken ct = default) =>
        GetAsync<TmdbSeason>($"tv/{tvId}/season/{season}?language={Uri.EscapeDataString(language ?? _opt.Language)}", ct, allowNotFound: true);

    public Task<TmdbEpisode?> GetEpisodeAsync(int tvId, int season, int episode, CancellationToken ct = default) =>
        GetAsync<TmdbEpisode>($"tv/{tvId}/season/{season}/episode/{episode}?language={_opt.Language}", ct, allowNotFound: true);

    public async Task<TmdbEpisodeGroupList> GetEpisodeGroupsAsync(int tvId, CancellationToken ct = default) =>
        await GetAsync<TmdbEpisodeGroupList>($"tv/{tvId}/episode_groups?language={_opt.Language}", ct, allowNotFound: true)
        ?? new TmdbEpisodeGroupList();

    public Task<TmdbEpisodeGroup?> GetEpisodeGroupAsync(string groupId, string? language = null, CancellationToken ct = default) =>
        GetAsync<TmdbEpisodeGroup>($"tv/episode_group/{Uri.EscapeDataString(groupId)}?language={Uri.EscapeDataString(language ?? _opt.Language)}", ct, allowNotFound: true);

    public Task<TmdbPage> GetListAsync(string path, IReadOnlyDictionary<string, string> query, CancellationToken ct = default)
    {
        var qs = string.Join("&", query
            .Where(kv => kv.Key != "language")
            .Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}"));
        return GetPageAsync($"{path}?language={_opt.Language}{(qs.Length > 0 ? "&" + qs : "")}", ct);
    }

    public async Task<List<TmdbGenre>> GetGenresAsync(TmdbType type, CancellationToken ct = default) =>
        (await GetAsync<TmdbGenreList>($"genre/{Segment(type)}/list?language={_opt.Language}", ct, allowNotFound: false))?.Genres ?? [];

    public async Task<List<TmdbProvider>> GetWatchProvidersAsync(TmdbType type, string region, CancellationToken ct = default) =>
        (await GetAsync<TmdbProviderList>($"watch/providers/{Segment(type)}?watch_region={Uri.EscapeDataString(region)}&language={_opt.Language}", ct, allowNotFound: false))?.Results ?? [];

    public Task<TmdbPerson?> GetPersonAsync(int id, string? language = null, CancellationToken ct = default) =>
        GetAsync<TmdbPerson>($"person/{id}?language={Uri.EscapeDataString(language ?? _opt.Language)}&append_to_response=combined_credits,external_ids", ct, allowNotFound: true);

    public Task<TmdbPage> SearchPeopleAsync(string query, CancellationToken ct = default) =>
        GetPageAsync($"search/person?query={Uri.EscapeDataString(query)}&page=1&include_adult=false&language={_opt.Language}", ct);

    public Task<TmdbCredits?> GetCreditsAsync(TmdbType type, int id, CancellationToken ct = default) =>
        GetAsync<TmdbCredits>(type == TmdbType.Movie
            ? $"movie/{id}/credits?language={_opt.Language}"
            : $"tv/{id}/aggregate_credits?language={_opt.Language}", ct, allowNotFound: true);

    public Task<TmdbCollection?> GetCollectionAsync(int id, CancellationToken ct = default) =>
        GetAsync<TmdbCollection>($"collection/{id}?language={_opt.Language}", ct, allowNotFound: true);

    public Task<TmdbImages?> GetImagesAsync(TmdbType type, int id, CancellationToken ct = default) =>
        GetAsync<TmdbImages>($"{Segment(type)}/{id}/images?include_image_language=es,en,null", ct, allowNotFound: true);

    public async Task<TmdbFindResult?> FindByImdbIdAsync(string imdbId, CancellationToken ct = default)
    {
        var res = await GetAsync<TmdbFindResponse>($"find/{Uri.EscapeDataString(imdbId)}?external_source=imdb_id&language={_opt.Language}", ct, allowNotFound: true);
        if (res?.MovieResults.FirstOrDefault() is { } m) return new TmdbFindResult(TmdbType.Movie, m.Id);
        if (res?.TvResults.FirstOrDefault() is { } t) return new TmdbFindResult(TmdbType.Tv, t.Id);
        return null;
    }

    private async Task<TmdbPage> GetPageAsync(string url, CancellationToken ct) =>
        await GetAsync<TmdbPage>(url, ct, allowNotFound: false) ?? new TmdbPage();

    private async Task<T?> GetAsync<T>(string url, CancellationToken ct, bool allowNotFound) where T : class
    {
        if (string.IsNullOrWhiteSpace(_opt.ReadAccessToken))
            throw new CatalogUnavailableException("Falta configurar Tmdb__ReadAccessToken.");

        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _opt.ReadAccessToken);
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        HttpResponseMessage res;
        try
        {
            res = await http.SendAsync(req, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "TMDB no respondió: {Url}", url);
            throw new CatalogUnavailableException("TMDB no responde.", ex);
        }

        using (res)
        {
            if (allowNotFound && res.StatusCode == HttpStatusCode.NotFound)
                return null;

            if (!res.IsSuccessStatusCode)
            {
                // Nunca loguear el token: solo la URL relativa y el código.
                logger.LogWarning("TMDB devolvió {Status} para {Url}", (int)res.StatusCode, url);
                throw new CatalogUnavailableException($"TMDB devolvió {(int)res.StatusCode}.");
            }

            await using var stream = await res.Content.ReadAsStreamAsync(ct);
            return await JsonSerializer.DeserializeAsync<T>(stream, Json, ct);
        }
    }

    public static string Segment(TmdbType type) => type == TmdbType.Movie ? "movie" : "tv";
}
