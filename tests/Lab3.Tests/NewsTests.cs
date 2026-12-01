using System.Net;
using System.Text.RegularExpressions;
using Lab3.Tests.Infrastructure;
using Lab3.Web.Data;
using Lab3.Web.Services;
using Lab3.Web.Services.Tmdb;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lab3.Tests;

/// <summary>PLAN-3 fase 21: secuelas y películas nuevas de los favoritos en la actividad.</summary>
public class NewsTests
{
    private const string Matrix = "/titulo/pelicula/603";
    private const string Keanu = "/persona/6384";

    private static string InDays(int days) => DateTime.UtcNow.AddDays(days).ToString("yyyy-MM-dd");

    private static int Cards(string html) => Regex.Matches(html, "data-feed-release").Count;

    private static async Task<(int Checked, int Found)> RunWatcherAsync(LabFactory app, bool clearCache = true)
    {
        if (clearCache) app.WithDb(db => db.ApiCache.Where(c => c.Key.StartsWith("tmdb:v1:news:")).ExecuteDelete());
        using var scope = app.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<FavoriteNews>().CheckAllAsync(TimeSpan.Zero);
    }

    [Fact]
    public async Task Favoritear_una_pelicula_muestra_las_otras_entregas_de_la_saga()
    {
        using var app = new LabFactory();
        app.Tmdb.ExtraSagaParts.AddRange(
        [
            new() { Id = 900001, Title = "Matrix 5", ReleaseDate = InDays(300), PosterPath = "/m5.jpg" },
            new() { Id = 900002, Title = "Matrix: proyecto sin fecha", ReleaseDate = "" },
            new() { Id = 900003, Title = "Matrix recién salida", ReleaseDate = InDays(-10) },
        ]);
        var ana = app.Client();
        await ana.RegisterAsync("ana");
        Assert.Contains("Seguí usuarios o favoriteá películas y actores", await ana.GetStringAsync("/actividad"));

        await ana.PostFormAsync(Matrix, "/favoritos/titulo/pelicula/603", []);

        var feed = await ana.GetStringAsync("/actividad");
        Assert.Equal(3, Cards(feed));
        Assert.Contains("Matrix 5", feed);
        Assert.Contains("Se estrena el", feed);
        Assert.Contains("Anunciada, sin fecha de estreno", feed);
        Assert.Matches("Se estrenó hace \\d+ días", feed);
        Assert.Contains("Nueva entrega de la saga <strong>Matrix: Colección</strong>", feed);
        Assert.DoesNotContain("Matrix Reloaded", feed); // salió en 2003: no es novedad
        Assert.Contains("data-bookmark data-tipo=\"pelicula\" data-tmdb-id=\"900001\"", feed);

        // Las películas nuevas quedan en Titles, para completarse la primera vez que alguien abra la ficha.
        var m5 = app.WithDb(db => db.Titles.Single(t => t.TmdbId == 900001));
        Assert.Equal("Matrix 5", m5.Name);
        Assert.True(m5.LastSyncedAt < DateTime.UtcNow.AddYears(-1));
        Assert.Equal(3, app.WithDb(db => db.RelatedReleases.Count(r => r.Reason == ReleaseReason.Saga && r.CollectionId == 2344)));

        // Otro usuario sin favoritos no ve nada.
        var beto = app.Client();
        await beto.RegisterAsync("beto");
        Assert.Equal(0, Cards(await beto.GetStringAsync("/actividad")));

        // Si Matrix 5 también es favorita, no se muestra como novedad.
        await ana.PostFormAsync(Matrix, "/favoritos/titulo/pelicula/900001", []); // TMDB falso no la tiene: 404, no cambia nada
        app.WithDb(db =>
        {
            db.FavoriteTitles.Add(new FavoriteTitle { UserId = db.Users.Single(u => u.UserName == "ana").Id, TitleId = db.Titles.Single(t => t.TmdbId == 900001).Id });
            return db.SaveChanges();
        });
        feed = await ana.GetStringAsync("/actividad");
        Assert.Equal(2, Cards(feed));

        // Pasados los 60 días, deja de ser novedad.
        var old = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-100));
        app.WithDb(db => db.Titles.Where(t => t.TmdbId == 900003).ExecuteUpdate(s => s.SetProperty(t => t.ReleaseDate, old)));
        feed = await ana.GetStringAsync("/actividad");
        Assert.Equal(1, Cards(feed));
        Assert.DoesNotContain("Matrix recién salida", feed);
    }

    [Fact]
    public async Task Favoritear_un_actor_muestra_sus_peliculas_nuevas_sin_cameos()
    {
        using var app = new LabFactory();
        app.Tmdb.ExtraKeanuCredits.AddRange(
        [
            new() { Id = 910001, MediaType = "movie", Title = "Keanu protagonista", ReleaseDate = InDays(200), Character = "Detective", Order = 0 },
            new() { Id = 910001, MediaType = "movie", Title = "Keanu protagonista", ReleaseDate = InDays(200), Character = "Detective", Order = 0 },
            new() { Id = 910002, MediaType = "movie", Title = "Cameo de Keanu", ReleaseDate = InDays(200), Character = "Hombre en el bar", Order = 30 },
            new() { Id = 910003, MediaType = "movie", Title = "Documental de Keanu", ReleaseDate = InDays(200), GenreIds = [99], Order = 1 },
            new() { Id = 910004, MediaType = "movie", Title = "Keanu como él mismo", ReleaseDate = InDays(200), Character = "Himself", Order = 0 },
            new() { Id = 910005, MediaType = "tv", Name = "Serie de Keanu", FirstAirDate = InDays(100), Character = "Agente", Order = 0 },
        ]);
        var ana = app.Client();
        await ana.RegisterAsync("ana");
        await ana.PostFormAsync(Keanu, "/favoritos/persona/6384", []);

        var feed = await ana.GetStringAsync("/actividad?ver=favoritos");
        Assert.Equal(1, Cards(feed));
        Assert.Contains("Keanu protagonista", feed);
        Assert.Contains("Con <a href=\"/persona/6384\">Keanu Reeves</a> como Detective", feed);
        Assert.DoesNotContain("Cameo de Keanu", feed);
        Assert.DoesNotContain("Documental de Keanu", feed);
        Assert.DoesNotContain("Keanu como él mismo", feed);
        Assert.DoesNotContain("Serie de Keanu", feed);
        Assert.DoesNotContain("John Wick", feed); // 2014: no es novedad
        Assert.Equal(1, app.WithDb(db => db.RelatedReleases.Count()));
    }

    [Fact]
    public async Task Una_pelicula_por_la_saga_y_por_el_actor_es_una_sola_tarjeta()
    {
        using var app = new LabFactory();
        app.Tmdb.ExtraSagaParts.Add(new() { Id = 920001, Title = "Matrix 6", ReleaseDate = InDays(400) });
        app.Tmdb.ExtraKeanuCredits.Add(new() { Id = 920001, MediaType = "movie", Title = "Matrix 6", ReleaseDate = InDays(400), Character = "Neo", Order = 0 });
        var ana = app.Client();
        await ana.RegisterAsync("ana");
        await ana.PostFormAsync(Matrix, "/favoritos/titulo/pelicula/603", []);
        await ana.PostFormAsync(Keanu, "/favoritos/persona/6384", []);

        var feed = await ana.GetStringAsync("/actividad");
        Assert.Equal(1, Cards(feed));
        Assert.Contains("Nueva entrega de la saga <strong>Matrix: Colección</strong>", feed);
        Assert.Contains("Con <a href=\"/persona/6384\">Keanu Reeves</a> como Neo", feed);
        Assert.Equal(2, app.WithDb(db => db.RelatedReleases.Count()));
        Assert.Equal(1, app.WithDb(db => db.Titles.Count(t => t.TmdbId == 920001)));
    }

    [Fact]
    public async Task La_revision_diaria_pregunta_una_vez_por_actor_y_no_duplica()
    {
        using var app = new LabFactory();
        var ana = app.Client();
        await ana.RegisterAsync("ana");
        var beto = app.Client();
        await beto.RegisterAsync("beto");
        await ana.PostFormAsync(Keanu, "/favoritos/persona/6384", []);
        await beto.PostFormAsync(Keanu, "/favoritos/persona/6384", []);
        await ana.PostFormAsync(Matrix, "/favoritos/titulo/pelicula/603", []);
        Assert.Equal(0, app.WithDb(db => db.RelatedReleases.Count()));

        // Se anuncia una película nueva.
        var announced = new TmdbItem { Id = 930001, MediaType = "movie", Title = "Anuncio nuevo", ReleaseDate = InDays(500), Character = "Héroe", Order = 2 };
        app.Tmdb.ExtraKeanuCredits.Add(announced);

        var calls = app.Tmdb.PersonCalls;
        var (checkedCount, found) = await RunWatcherAsync(app);
        Assert.Equal(2, checkedCount);      // una saga + un actor (aunque lo tengan dos usuarios)
        Assert.Equal(1, app.Tmdb.PersonCalls - calls);
        Assert.Equal(1, found);
        Assert.Contains("Anuncio nuevo", await beto.GetStringAsync("/actividad"));

        // Segunda pasada: no duplica. Y si cambia la fecha de estreno, se actualiza.
        announced.ReleaseDate = InDays(600);
        (_, found) = await RunWatcherAsync(app);
        Assert.Equal(0, found);
        Assert.Equal(1, app.WithDb(db => db.RelatedReleases.Count()));
        Assert.Equal(DateOnly.FromDateTime(DateTime.UtcNow.AddDays(600)), app.WithDb(db => db.Titles.Single(t => t.TmdbId == 930001).ReleaseDate));

        // Con el cache vigente no se vuelve a pedir a TMDB.
        calls = app.Tmdb.PersonCalls;
        await RunWatcherAsync(app, clearCache: false);
        Assert.Equal(calls, app.Tmdb.PersonCalls);
    }

    [Fact]
    public async Task Filtros_de_la_actividad()
    {
        using var app = new LabFactory();
        app.Tmdb.ExtraSagaParts.Add(new() { Id = 900001, Title = "Matrix 5", ReleaseDate = InDays(300) });
        var beto = app.Client();
        await beto.RegisterAsync("beto");
        await beto.PostFormAsync(Matrix + "/review", Matrix + "/review", new() { ["Rating"] = "9", ["Body"] = "Beto opina que es genial.", ["HasSpoilers"] = "false" });

        var ana = app.Client();
        await ana.RegisterAsync("ana");
        await ana.PostFormAsync("/usuario/beto", "/usuario/beto/seguir", []);
        await ana.PostFormAsync(Matrix, "/favoritos/titulo/pelicula/603", []);

        var all = await ana.GetStringAsync("/actividad");
        Assert.Contains("Beto opina que es genial.", all);
        Assert.Equal(1, Cards(all));

        var following = await ana.GetStringAsync("/actividad?ver=seguidos");
        Assert.Contains("Beto opina que es genial.", following);
        Assert.Equal(0, Cards(following));

        var favorites = await ana.GetStringAsync("/actividad?ver=favoritos");
        Assert.DoesNotContain("Beto opina que es genial.", favorites);
        Assert.Equal(1, Cards(favorites));
    }

    [Fact]
    public async Task Si_TMDB_no_responde_el_favorito_se_guarda_igual()
    {
        using var app = new LabFactory();
        app.Tmdb.ExtraSagaParts.Add(new() { Id = 900001, Title = "Matrix 5", ReleaseDate = InDays(300) });
        var ana = app.Client();
        await ana.RegisterAsync("ana");
        await ana.GetStringAsync(Matrix); // el detalle queda en cache

        app.Tmdb.Fail = true;
        var res = await ana.PostFormAsync(Matrix, "/favoritos/titulo/pelicula/603", []);
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal(1, app.WithDb(db => db.FavoriteTitles.Count()));
        Assert.Equal(0, app.WithDb(db => db.RelatedReleases.Count()));

        // Al volver TMDB, la revisión diaria la encuentra.
        app.Tmdb.Fail = false;
        var (_, found) = await RunWatcherAsync(app);
        Assert.Equal(1, found);
    }
}
