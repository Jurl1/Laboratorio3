using System.Net;
using Lab3.Tests.Infrastructure;
using Lab3.Web.Data;
using Lab3.Web.Services.Catalog;
using Lab3.Web.Services.Tmdb;

namespace Lab3.Tests;

public class EpisodeTests
{
    private const string Series = "/titulo/serie/1396";
    private const string Season1 = Series + "/temporada/1";
    private const string Ep1 = Season1 + "/episodio/1";

    private static Dictionary<string, string> Review(int rating, string body) => new()
    {
        ["Rating"] = rating.ToString(),
        ["Body"] = body,
        ["HasSpoilers"] = "false",
    };

    [Fact]
    public void Temporadas_en_orden_con_especiales_al_final()
    {
        var seasons = TmdbMapper.Seasons(FakeTmdb.BreakingBad());
        Assert.Equal([1, 2, 0], seasons.Select(s => s.Number));
        Assert.Equal("Especiales", seasons[^1].Name);

        var s1 = TmdbMapper.ToSeason(FakeTmdb.BreakingBadSeason1(), 1396);
        Assert.Equal(3, s1.Episodes.Count);
        Assert.Equal(new DateOnly(2008, 1, 20), s1.Episodes[0].AirDate);
        Assert.Equal(58, s1.Episodes[0].RuntimeMinutes);
    }

    [Fact]
    public async Task La_serie_muestra_sus_temporadas_y_la_temporada_sus_episodios()
    {
        using var app = new LabFactory();
        var client = app.Client();

        var series = await client.GetStringAsync(Series);
        Assert.Contains("href=\"/titulo/serie/1396/temporada/1\"", series);
        Assert.Contains("3 episodios", series);
        // Las películas no tienen temporadas.
        Assert.DoesNotContain("/temporada/", await client.GetStringAsync("/titulo/pelicula/603"));

        var season = await client.GetStringAsync(Season1);
        Assert.Contains("Piloto", season);
        Assert.Contains("El gato está en la bolsa", season);
        Assert.Contains("href=\"/titulo/serie/1396/temporada/1/episodio/2\"", season);
        Assert.Contains("Próximamente", season);
    }

    [Theory]
    [InlineData(Series + "/temporada/9")]
    [InlineData(Season1 + "/episodio/99")]
    [InlineData("/titulo/serie/603/temporada/1")]
    public async Task Temporadas_o_episodios_inexistentes_dan_404(string url)
    {
        using var app = new LabFactory();
        Assert.Equal(HttpStatusCode.NotFound, (await app.Client().GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Review_de_episodio_separada_de_la_de_la_serie()
    {
        using var app = new LabFactory();
        var a = app.Client();
        await a.RegisterAsync("ana");

        var res = await a.PostFormAsync(Ep1 + "/review", Ep1 + "/review", Review(10, "El mejor piloto de la historia."));
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        // Editar no duplica: una review por usuario por episodio.
        await a.PostFormAsync(Ep1 + "/review", Ep1 + "/review", Review(9, "Muy bueno, aunque arranca lento."));
        // Y la serie completa tiene su propia review.
        await a.PostFormAsync(Series + "/review", Series + "/review", Review(8, "Gran serie de principio a fin."));

        Assert.Equal(2, app.WithDb(db => db.Reviews.Count()));
        var episodeReview = app.WithDb(db => db.Reviews.Single(r => r.EpisodeId != null));
        Assert.Equal(9, episodeReview.Rating);
        Assert.Equal("Piloto", app.WithDb(db => db.Episodes.Single().Name));

        var ep = await a.GetStringAsync(Ep1);
        Assert.Contains("Muy bueno, aunque arranca lento.", ep);
        Assert.DoesNotContain("Gran serie de principio a fin.", ep);
        Assert.Contains("data-my-review", ep);

        // El promedio de la serie solo cuenta la review de la serie.
        var series = await a.GetStringAsync(Series);
        Assert.Contains("Gran serie de principio a fin.", series);
        Assert.DoesNotContain("Muy bueno, aunque arranca lento.", series);
        Assert.Contains("Comunidad Lab3 · <span data-community-count>1</span> <span data-community-word>puntaje</span>", series);

        // En la temporada aparece mi puntaje y el promedio del episodio.
        var season = await a.GetStringAsync(Season1);
        Assert.Contains("data-my-rating=\"9\"", season);

        // En el home la review del episodio dice a qué episodio corresponde.
        var home = await a.GetStringAsync("/");
        Assert.Contains("T1 E1", home);
        Assert.Contains("href=\"" + Ep1 + "\"", home);

        // El póster de la serie muestra mi puntaje de la serie (8), no el del episodio.
        Assert.Contains("data-my-rating=\"8\"", await a.GetStringAsync("/buscar?q=breaking&tab=series"));
    }

    [Fact]
    public async Task Episodio_sin_emitir_no_se_puede_resenar()
    {
        using var app = new LabFactory();
        var a = app.Client();
        await a.RegisterAsync("ana");
        const string ep3 = Season1 + "/episodio/3";

        Assert.Contains("Se emite el 1 de enero de 2099", await a.GetStringAsync(ep3));
        var res = await a.GetAsync(ep3 + "/review");
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);

        res = await a.PostFormAsync(Ep1, ep3 + "/review", Review(7, "Todavía no lo vi pero seguro está bueno."));
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal(0, app.WithDb(db => db.Reviews.Count()));
    }

    [Fact]
    public async Task Borrar_review_de_episodio_y_likes_de_otros()
    {
        using var app = new LabFactory();
        var a = app.Client();
        await a.RegisterAsync("ana");
        await a.PostFormAsync(Ep1 + "/review", Ep1 + "/review", Review(10, "El mejor piloto de la historia."));

        // El formulario de edición conoce el episodio.
        var form = await a.GetStringAsync(Ep1 + "/review");
        Assert.Contains("T1 E1 · Piloto", form);

        var res = await a.PostFormAsync(Ep1, Ep1 + "/review/borrar", []);
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal(0, app.WithDb(db => db.Reviews.Count()));
    }

    [Fact]
    public async Task Cliente_TMDB_pide_la_temporada()
    {
        var handler = new SeasonHandler();
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.themoviedb.org/3/") };
        var client = new TmdbClient(http,
            Microsoft.Extensions.Options.Options.Create(new TmdbOptions { ReadAccessToken = "t" }),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<TmdbClient>.Instance);

        var season = await client.GetSeasonAsync(1396, 1);
        Assert.Equal("https://api.themoviedb.org/3/tv/1396/season/1?language=es-MX", handler.Url);
        var ep = Assert.Single(season!.Episodes);
        Assert.Equal("Piloto", ep.Name);
        Assert.Equal("/still.jpg", ep.StillPath);
        Assert.Equal(58, ep.Runtime);
    }

    private sealed class SeasonHandler : HttpMessageHandler
    {
        public string? Url { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Url = request.RequestUri!.ToString();
            const string json = """
            { "season_number": 1, "name": "Temporada 1", "air_date": "2008-01-20", "episodes": [
              { "season_number": 1, "episode_number": 1, "name": "Piloto", "air_date": "2008-01-20",
                "still_path": "/still.jpg", "runtime": 58, "vote_average": 8.4, "vote_count": 300 } ] }
            """;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
            });
        }
    }
}
