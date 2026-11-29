using Lab3.Web.Data;
using Lab3.Web.Services.Tmdb;
using Lab3.Web.Services.YouTube;

namespace Lab3.Tests.Infrastructure;

/// <summary>TMDB falso con datos fijos. Con Fail = true simula que TMDB no responde.</summary>
public sealed class FakeTmdb : ITmdbClient
{
    public bool Fail { get; set; }
    public int DetailCalls { get; private set; }

    public static TmdbItem Matrix() => new()
    {
        Id = 603,
        MediaType = "movie",
        Title = "Matrix",
        OriginalTitle = "The Matrix",
        ReleaseDate = "1999-03-30",
        Overview = "Un hacker descubre la verdad sobre su realidad.",
        PosterPath = "/matrix.jpg",
        BackdropPath = "/matrix-bg.jpg",
        GenreIds = [28, 878],
        Genres = [new() { Id = 28, Name = "Acción" }, new() { Id = 878, Name = "Ciencia ficción" }],
        OriginalLanguage = "en",
        VoteAverage = 8.22,
        VoteCount = 25000,
        Runtime = 136,
        Videos = new()
        {
            Results =
            [
                new() { Key = "teaser1", Site = "YouTube", Type = "Teaser", Language = "en" },
                new() { Key = "trailerEN", Site = "YouTube", Type = "Trailer", Official = true, Language = "en" },
                new() { Key = "trailerES", Site = "YouTube", Type = "Trailer", Official = false, Language = "es" },
            ],
        },
        Credits = new() { Cast = [new() { Name = "Keanu Reeves", Character = "Neo", Order = 0 }] },
        WatchProviders = new()
        {
            Results = new()
            {
                ["AR"] = new()
                {
                    Link = "https://www.themoviedb.org/movie/603/watch?locale=AR",
                    Flatrate = [new() { ProviderName = "Max", LogoPath = "/max.jpg" }],
                },
            },
        },
        ExternalIds = new() { ImdbId = "tt0133093" },
        Keywords = new() { Keywords = [new() { Id = 1, Name = "hacker" }] },
        Recommendations = new() { Results = [new() { Id = 604, MediaType = "movie", Title = "Matrix Reloaded", ReleaseDate = "2003-05-15", PosterPath = "/reloaded.jpg" }] },
        Similar = new() { Results = [new() { Id = 9999, Title = "Black Cougar", ReleaseDate = "2002-01-01", PosterPath = "/bc.jpg" }] },
    };

    public static TmdbItem AttackOnTitan() => new()
    {
        Id = 1429,
        MediaType = "tv",
        Name = "Ataque a los titanes",
        OriginalName = "進撃の巨人",
        FirstAirDate = "2013-04-07",
        GenreIds = [16, 10759],
        Genres = [new() { Id = 16, Name = "Animación" }],
        OriginCountry = ["JP"],
        OriginalLanguage = "ja",
        VoteAverage = 8.7,
        VoteCount = 7000,
        NumberOfSeasons = 4,
        EpisodeRunTime = [24],
        Keywords = new() { Results = [new() { Id = 210024, Name = "anime" }] },
        ExternalIds = new() { ImdbId = "tt2560140" },
    };

    public static TmdbItem BreakingBad() => new()
    {
        Id = 1396,
        MediaType = "tv",
        Name = "Breaking Bad",
        FirstAirDate = "2008-01-20",
        GenreIds = [18],
        Genres = [new() { Id = 18, Name = "Drama" }],
        OriginCountry = ["US"],
        OriginalLanguage = "en",
        VoteAverage = 8.9,
        VoteCount = 14000,
        NumberOfSeasons = 5,
        Seasons =
        [
            new() { SeasonNumber = 0, Name = "Especiales", EpisodeCount = 2, AirDate = "2009-02-17" },
            new() { SeasonNumber = 1, Name = "Temporada 1", EpisodeCount = 3, AirDate = "2008-01-20", PosterPath = "/bb-s1.jpg" },
            new() { SeasonNumber = 2, Name = "Temporada 2", EpisodeCount = 1, AirDate = "2009-03-08" },
        ],
    };

    /// <summary>Temporada 1 de Breaking Bad (el episodio 3 es "futuro" para probar la regla de estreno).</summary>
    public static TmdbSeason BreakingBadSeason1() => new()
    {
        SeasonNumber = 1,
        Name = "Temporada 1",
        AirDate = "2008-01-20",
        Overview = "Un profesor de química descubre que tiene cáncer.",
        Episodes =
        [
            new() { SeasonNumber = 1, EpisodeNumber = 1, Name = "Piloto", AirDate = "2008-01-20", Runtime = 58, VoteAverage = 8.4, VoteCount = 300, StillPath = "/ep1.jpg", Overview = "Walter White empieza a cocinar." },
            new() { SeasonNumber = 1, EpisodeNumber = 2, Name = "El gato está en la bolsa", AirDate = "2008-01-27", Runtime = 48, VoteAverage = 8.1, VoteCount = 250 },
            new() { SeasonNumber = 1, EpisodeNumber = 3, Name = "Episodio del futuro", AirDate = "2099-01-01" },
        ],
    };

    public Task<TmdbPage> GetTrendingAsync(TmdbType type, CancellationToken ct = default)
    {
        Check();
        return Task.FromResult(new TmdbPage
        {
            Page = 1,
            TotalPages = 1,
            Results = type == TmdbType.Movie ? [Matrix()] : [BreakingBad()],
        });
    }

    public Task<TmdbPage> DiscoverAnimeAsync(TmdbType type, CancellationToken ct = default)
    {
        Check();
        return Task.FromResult(new TmdbPage { Page = 1, TotalPages = 1, Results = [AttackOnTitan()] });
    }

    public Task<TmdbPage> SearchMultiAsync(string query, int page, CancellationToken ct = default)
    {
        Check();
        return Task.FromResult(new TmdbPage
        {
            Page = page,
            TotalPages = 1,
            Results = [Matrix(), BreakingBad(), AttackOnTitan(), new TmdbItem { Id = 6384, MediaType = "person", Name = "Keanu Reeves" }],
        });
    }

    public Task<TmdbItem?> GetDetailAsync(TmdbType type, int id, CancellationToken ct = default)
    {
        Check();
        DetailCalls++;
        TmdbItem? item = (type, id) switch
        {
            (TmdbType.Movie, 603) => Matrix(),
            (TmdbType.Tv, 1429) => AttackOnTitan(),
            (TmdbType.Tv, 1396) => BreakingBad(),
            (TmdbType.Movie, 1000) => new TmdbItem { Id = 1000, Title = "Película del futuro", ReleaseDate = "2099-12-31" },
            (TmdbType.Movie, 1001) => new TmdbItem { Id = 1001, Title = "Proyecto sin fecha", ReleaseDate = "" },
            _ => null,
        };
        return Task.FromResult(item);
    }

    public Task<TmdbSeason?> GetSeasonAsync(int tvId, int season, CancellationToken ct = default)
    {
        Check();
        TmdbSeason? s = (tvId, season) switch
        {
            (1396, 1) => BreakingBadSeason1(),
            (1396, 2) => new TmdbSeason { SeasonNumber = 2, Name = "Temporada 2", Episodes = [new() { SeasonNumber = 2, EpisodeNumber = 1, Name = "Siete treinta y siete", AirDate = "2009-03-08" }] },
            _ => null,
        };
        return Task.FromResult(s);
    }

    private void Check()
    {
        if (Fail) throw new CatalogUnavailableException("TMDB no responde.");
    }
}

public sealed class FakeYouTube : IYouTubeClient
{
    public int Calls { get; private set; }
    public bool IsConfigured => true;

    public Task<List<YouTubeVideo>> SearchAsync(string query, int max, CancellationToken ct = default)
    {
        Calls++;
        return Task.FromResult(new List<YouTubeVideo>
        {
            new("abcDEF12345", "Matrix: análisis <completo>", "Canal de cine", DateTime.UtcNow, 12345, TimeSpan.FromMinutes(14)),
        });
    }
}
