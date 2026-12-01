using Lab3.Web.Data;
using Lab3.Web.Services.Gemini;
using Lab3.Web.Services.Tmdb;
using Lab3.Web.Services.YouTube;

namespace Lab3.Tests.Infrastructure;

/// <summary>TMDB falso con datos fijos. Con Fail = true simula que TMDB no responde.</summary>
public sealed class FakeTmdb : ITmdbClient
{
    public bool Fail { get; set; }
    public int DetailCalls { get; private set; }
    /// <summary>Partes extra de la saga de Matrix (2344) y créditos extra de Keanu Reeves, para las novedades (PLAN-3 fase 21).</summary>
    public List<TmdbItem> ExtraSagaParts { get; } = [];
    public List<TmdbItem> ExtraKeanuCredits { get; } = [];
    public int PersonCalls { get; private set; }
    public int CollectionCalls { get; private set; }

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
        Credits = new() { Cast = [new() { Id = 6384, Name = "Keanu Reeves", Character = "Neo", Order = 0 }] },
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
        Status = "Released",
        Budget = 63_000_000,
        Revenue = 463_517_383,
        ProductionCompanies = [new() { Name = "Warner Bros. Pictures" }],
        ProductionCountries = [new() { Iso = "US", Name = "United States of America" }],
        SpokenLanguages = [new() { Iso = "en", EnglishName = "English", Name = "English" }],
        BelongsToCollection = new() { Id = 2344, Name = "Matrix: Colección" },
        ReleaseDates = new() { Results = [new() { Iso = "AR", ReleaseDates = [new() { Certification = "13", Type = 3 }] }] },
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
            (TmdbType.Tv, MarukoId) => Maruko(),
            (TmdbType.Movie, 1000) => new TmdbItem { Id = 1000, Title = "Película del futuro", ReleaseDate = "2099-12-31" },
            (TmdbType.Movie, 1001) => new TmdbItem { Id = 1001, Title = "Proyecto sin fecha", ReleaseDate = "" },
            _ => null,
        };
        return Task.FromResult(item);
    }

    /// <summary>Pedidos de temporada por idioma ("default" = el configurado), para verificar que no se pide de más.</summary>
    public List<string> SeasonLanguages { get; } = [];

    public const int MarukoId = 57775;

    /// <summary>Anime largo al estilo de Chibi Maruko-chan: japonés, sin imágenes y con nombres genéricos en español.</summary>
    public static TmdbItem Maruko() => new()
    {
        Id = MarukoId,
        MediaType = "tv",
        Name = "Chibi Maruko-chan",
        OriginalName = "ちびまる子ちゃん",
        FirstAirDate = "1990-01-07",
        GenreIds = [16, 35],
        Genres = [new() { Id = 16, Name = "Animación" }],
        OriginCountry = ["JP"],
        OriginalLanguage = "ja",
        BackdropPath = "/maruko-bg.jpg",
        PosterPath = "/maruko.jpg",
        NumberOfSeasons = 2,
        Seasons =
        [
            new() { SeasonNumber = 1, Name = "Temporada 1", EpisodeCount = 3, AirDate = "1990-01-07" },
            new() { SeasonNumber = 99, Name = "Temporada 99", EpisodeCount = 120, AirDate = "1995-01-08" },
        ],
        NextEpisodeToAir = new() { SeasonNumber = 99, EpisodeNumber = 121, Name = "Episodio 121", AirDate = "2099-01-04" },
    };

    /// <summary>Temporada 99: 120 episodios, de 1995 a 2026. En español los nombres son genéricos.</summary>
    private static TmdbSeason MarukoSeason99(string language)
    {
        var episodes = Enumerable.Range(1, 120).Select(n => new TmdbEpisode
        {
            SeasonNumber = 99,
            EpisodeNumber = n,
            AirDate = $"{1995 + (n - 1) * 31 / 119:0000}-01-08",
            Name = language switch
            {
                "en-US" => $"Maruko Goes to the Beach {n}",
                "ja-JP" => $"まる子、海へ行く {n}",
                _ => $"Episodio {n}",
            },
            Overview = language == "en-US" ? $"Maruko and her family, part {n}." : "",
            StillPath = null,
        }).ToList();
        // Un episodio sí tiene título en español.
        if (language is not ("en-US" or "ja-JP")) episodes[0].Name = "Maruko va a la playa";
        return new TmdbSeason { SeasonNumber = 99, Name = "Temporada 99", AirDate = "1995-01-08", Episodes = episodes };
    }

    public Task<TmdbSeason?> GetSeasonAsync(int tvId, int season, string? language = null, CancellationToken ct = default)
    {
        Check();
        SeasonLanguages.Add(language ?? "default");
        TmdbSeason? s = (tvId, season) switch
        {
            (1396, 1) when language == "en-US" => BreakingBadSeason1English(),
            (1396, 1) => BreakingBadSeason1(),
            (1396, 2) => new TmdbSeason { SeasonNumber = 2, Name = "Temporada 2", Episodes = [new() { SeasonNumber = 2, EpisodeNumber = 1, Name = "Siete treinta y siete", AirDate = "2009-03-08" }] },
            (MarukoId, 99) => MarukoSeason99(language ?? "es-MX"),
            _ => null,
        };
        return Task.FromResult(s);
    }

    private static TmdbSeason BreakingBadSeason1English()
    {
        var s = BreakingBadSeason1();
        s.Episodes[0].Name = "Pilot";
        s.Episodes[1].Name = "Cat's in the Bag...";
        s.Episodes[2].Name = "Future Episode";
        return s;
    }

    public Task<TmdbEpisode?> GetEpisodeAsync(int tvId, int season, int episode, CancellationToken ct = default)
    {
        Check();
        TmdbEpisode? e = (tvId, season, episode) == (1396, 1, 1)
            ? new TmdbEpisode
            {
                SeasonNumber = 1,
                EpisodeNumber = 1,
                Name = "Piloto",
                Crew = [new() { Name = "Vince Gilligan", Job = "Director" }, new() { Name = "Vince Gilligan", Job = "Writer" }, new() { Name = "Michael Slovis", Job = "Director of Photography" }],
                GuestStars = [new() { Name = "Max Arciniega", Character = "Krazy-8", Order = 0 }],
            }
            : null;
        return Task.FromResult(e);
    }

    public Task<TmdbEpisodeGroupList> GetEpisodeGroupsAsync(int tvId, CancellationToken ct = default)
    {
        Check();
        var list = new TmdbEpisodeGroupList();
        if (tvId == MarukoId)
            list.Results.Add(new() { Id = "5b11ba820e0a265abe00a0ab", Name = "Por año", Type = 1, GroupCount = 2, EpisodeCount = 4 });
        return Task.FromResult(list);
    }

    public Task<TmdbEpisodeGroup?> GetEpisodeGroupAsync(string groupId, string? language = null, CancellationToken ct = default)
    {
        Check();
        if (groupId != "5b11ba820e0a265abe00a0ab") return Task.FromResult<TmdbEpisodeGroup?>(null);
        var season = MarukoSeason99(language ?? "es-MX").Episodes;
        return Task.FromResult<TmdbEpisodeGroup?>(new TmdbEpisodeGroup
        {
            Id = groupId,
            Name = "Por año",
            Groups =
            [
                new() { Name = "1995", Order = 0, Episodes = season.Take(2).ToList() },
                new() { Name = "1996", Order = 1, Episodes = season.Skip(2).Take(2).ToList() },
            ],
        });
    }

    /// <summary>Pedidos de listas/discover recibidos: (path, parámetros).</summary>
    public List<(string Path, Dictionary<string, string> Query)> ListCalls { get; } = [];

    public Task<TmdbPage> GetListAsync(string path, IReadOnlyDictionary<string, string> query, CancellationToken ct = default)
    {
        Check();
        ListCalls.Add((path, new Dictionary<string, string>(query)));
        var page = int.Parse(query.GetValueOrDefault("page", "1"));
        List<TmdbItem> results = path.Contains("tv") ? [BreakingBad(), AttackOnTitan()] : [Matrix()];
        return Task.FromResult(new TmdbPage { Page = page, TotalPages = 50, TotalResults = 1000, Results = results });
    }

    public Task<List<TmdbGenre>> GetGenresAsync(TmdbType type, CancellationToken ct = default)
    {
        Check();
        return Task.FromResult(new List<TmdbGenre> { new() { Id = 28, Name = "Acción" }, new() { Id = 16, Name = "Animación" }, new() { Id = 878, Name = "Ciencia ficción" } });
    }

    public Task<List<TmdbProvider>> GetWatchProvidersAsync(TmdbType type, string region, CancellationToken ct = default)
    {
        Check();
        return Task.FromResult(new List<TmdbProvider>
        {
            new() { ProviderId = 8, ProviderName = "Netflix", LogoPath = "/netflix.jpg", DisplayPriority = 1 },
            new() { ProviderId = 1899, ProviderName = "Max", LogoPath = "/max.jpg", DisplayPriority = 2 },
        });
    }

    public Task<TmdbPerson?> GetPersonAsync(int id, string? language = null, CancellationToken ct = default)
    {
        Check();
        PersonCalls++;
        if (id != 6384) return Task.FromResult<TmdbPerson?>(null);
        return Task.FromResult<TmdbPerson?>(new TmdbPerson
        {
            Id = 6384,
            Name = "Keanu Reeves",
            // Sin biografía en español: se completa con la de inglés.
            Biography = language == "en-US" ? "Keanu Charles Reeves is a Canadian actor." : "",
            Birthday = "1964-09-02",
            PlaceOfBirth = "Beirut, Lebanon",
            KnownForDepartment = "Acting",
            ImdbId = "nm0000206",
            CombinedCredits = new()
            {
                Cast =
                [
                    new() { Id = 603, MediaType = "movie", Title = "Matrix", ReleaseDate = "1999-03-30", Character = "Neo", PosterPath = "/m.jpg", VoteCount = 25000 },
                    new() { Id = 603, MediaType = "movie", Title = "Matrix", ReleaseDate = "1999-03-30", Character = "Neo", PosterPath = "/m.jpg", VoteCount = 25000 },
                    new() { Id = 245891, MediaType = "movie", Title = "John Wick", ReleaseDate = "2014-10-22", Character = "John Wick", PosterPath = "/jw.jpg", VoteCount = 18000 },
                    .. ExtraKeanuCredits,
                ],
                Crew = [new() { Id = 99999, MediaType = "movie", Title = "Man of Tai Chi", ReleaseDate = "2013-07-04", Job = "Director", Department = "Directing" }],
            },
        });
    }

    /// <summary>search/person: actores y una directora (para probar que solo cuentan los actores).</summary>
    public Task<TmdbPage> SearchPeopleAsync(string query, CancellationToken ct = default)
    {
        Check();
        var q = query.ToLowerInvariant();
        List<TmdbItem> results = q switch
        {
            _ when q.Contains("keanu") => [new() { Id = 6384, MediaType = "person", Name = "Keanu Reeves", KnownForDepartment = "Acting", ProfilePath = "/keanu.jpg", KnownFor = [new() { Id = 603, MediaType = "movie", Title = "Matrix" }] }],
            _ when q.Contains("fishburne") => [new() { Id = 2975, MediaType = "person", Name = "Laurence Fishburne", KnownForDepartment = "Acting", ProfilePath = "/lf.jpg" }],
            _ when q.Contains("wachowski") => [new() { Id = 9339, MediaType = "person", Name = "Lana Wachowski", KnownForDepartment = "Directing" }],
            _ => [],
        };
        return Task.FromResult(new TmdbPage { Page = 1, TotalPages = 1, TotalResults = results.Count, Results = results });
    }

    public Task<TmdbCredits?> GetCreditsAsync(TmdbType type, int id, CancellationToken ct = default)
    {
        Check();
        TmdbCredits? c = (type, id) switch
        {
            (TmdbType.Movie, 603) => new TmdbCredits
            {
                Cast = [new() { Id = 6384, Name = "Keanu Reeves", Character = "Neo", Order = 0 }, new() { Id = 2975, Name = "Laurence Fishburne", Character = "Morpheus", Order = 1 }],
                Crew = [new() { Id = 9339, Name = "Lana Wachowski", Job = "Director", Department = "Directing" }, new() { Id = 9339, Name = "Lana Wachowski", Job = "Writer", Department = "Writing" }],
            },
            _ => null,
        };
        return Task.FromResult(c);
    }

    public Task<TmdbCollection?> GetCollectionAsync(int id, CancellationToken ct = default)
    {
        Check();
        CollectionCalls++;
        return Task.FromResult<TmdbCollection?>(id != 2344 ? null : new TmdbCollection
        {
            Id = 2344,
            Name = "Matrix: Colección",
            Overview = "La saga completa.",
            Parts =
            [
                new() { Id = 604, Title = "Matrix Reloaded", ReleaseDate = "2003-05-15" },
                new() { Id = 603, Title = "Matrix", ReleaseDate = "1999-03-30" },
                .. ExtraSagaParts,
            ],
        });
    }

    public Task<TmdbImages?> GetImagesAsync(TmdbType type, int id, CancellationToken ct = default)
    {
        Check();
        return Task.FromResult<TmdbImages?>((type, id) != (TmdbType.Movie, 603) ? null : new TmdbImages
        {
            Backdrops = [new() { FilePath = "/fondo1.jpg", Width = 1920, Height = 1080, VoteAverage = 5 }],
            Posters = [new() { FilePath = "/poster1.jpg", Width = 1000, Height = 1500, VoteAverage = 5 }, new() { FilePath = "/poster2.jpg", Width = 1000, Height = 1500 }],
        });
    }

    public Task<TmdbFindResult?> FindByImdbIdAsync(string imdbId, CancellationToken ct = default)
    {
        Check();
        TmdbFindResult? r = imdbId switch
        {
            "tt0133093" => new(TmdbType.Movie, 603),
            "tt0903747" => new(TmdbType.Tv, 1396),
            _ => null,
        };
        return Task.FromResult(r);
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

/// <summary>Gemini falso: devuelve lo que diga el test (o tira "no disponible").</summary>
public sealed class FakeGemini : IGeminiClient
{
    public bool IsConfigured { get; set; } = true;
    public int Calls { get; private set; }
    public string? LastMimeType { get; private set; }
    public bool Unavailable { get; set; }
    /// <summary>Como un 503 de Google: modelo saturado.</summary>
    public bool Overloaded { get; set; }
    public ActorGuess Next { get; set; } = new([new ActorCandidate("Keanu Reeves", 0.92)]);

    public Task<ActorGuess> IdentifyActorAsync(byte[] image, string mimeType, CancellationToken ct = default)
    {
        Calls++;
        LastMimeType = mimeType;
        if (Unavailable) throw new GeminiUnavailableException("Gemini: se terminó la cuota.");
        if (Overloaded) throw new GeminiUnavailableException("503 UNAVAILABLE: The model is overloaded.", status: 503);
        return Task.FromResult(Next);
    }
}

/// <summary>Descargas de imágenes por URL falsas: solo responden las URLs que cargue el test.</summary>
public sealed class FakeRemoteImages : Lab3.Web.Services.IRemoteImageFetcher
{
    public Dictionary<string, byte[]> Images { get; } = [];
    public List<string> Requested { get; } = [];

    public Task<byte[]> FetchAsync(string url, long maxBytes, CancellationToken ct = default)
    {
        Requested.Add(url);
        Lab3.Web.Services.RemoteImageFetcher.Validate(url);
        if (!Images.TryGetValue(url, out var bytes))
            throw new Lab3.Web.Services.RemoteImageException(Lab3.Web.Services.RemoteImageFetcher.DownloadError);
        if (bytes.Length > maxBytes)
            throw new Lab3.Web.Services.RemoteImageException("La imagen de esa URL pesa más de 4 MB.");
        return Task.FromResult(bytes);
    }
}
