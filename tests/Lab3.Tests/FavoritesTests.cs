using System.Net;
using System.Text.Json;
using Lab3.Tests.Infrastructure;
using Lab3.Web.Controllers;
using Lab3.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Lab3.Tests;

/// <summary>PLAN-3 fases 19 y 20: favoritos de títulos y de actores.</summary>
public class FavoritesTests
{
    private const string Matrix = "/titulo/pelicula/603";

    /// <summary>Como el JS: fetch con el token en el header y pidiendo JSON.</summary>
    internal static async Task<(HttpStatusCode Status, JsonElement Json)> ToggleJsonAsync(HttpClient client, string page, string action)
    {
        var token = await client.GetTokenAsync(page);
        var req = new HttpRequestMessage(HttpMethod.Post, action);
        req.Headers.Add("RequestVerificationToken", token);
        req.Headers.Add("Accept", "application/json");
        var res = await client.SendAsync(req);
        var body = await res.Content.ReadAsStringAsync();
        return (res.StatusCode, body.Length > 0 ? JsonDocument.Parse(body).RootElement : default);
    }

    [Fact]
    public async Task Favoritear_y_desfavoritear_pelicula_serie_y_anime()
    {
        using var app = new LabFactory();
        var ana = app.Client();
        await ana.RegisterAsync("ana");

        // Formulario sin JS: redirige a la ficha con un mensaje.
        var res = await ana.PostFormAsync(Matrix, "/favoritos/titulo/pelicula/603", []);
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal(Matrix, res.Headers.Location?.OriginalString);
        Assert.Contains("En favoritos", await ana.GetStringAsync(Matrix));

        // Con JS: JSON.
        var (status, json) = await ToggleJsonAsync(ana, "/titulo/serie/1396", "/favoritos/titulo/serie/1396");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.True(json.GetProperty("favorito").GetBoolean());
        await ToggleJsonAsync(ana, "/titulo/serie/1429", "/favoritos/titulo/serie/1429"); // anime

        Assert.Equal(3, app.WithDb(db => db.FavoriteTitles.Count()));
        // La saga queda guardada al favoritear (sirve para las novedades).
        Assert.Equal(2344, app.WithDb(db => db.Titles.Single(t => t.TmdbId == 603).CollectionId));
        Assert.Equal("Matrix: Colección", app.WithDb(db => db.Titles.Single(t => t.TmdbId == 603).CollectionName));
        Assert.Null(app.WithDb(db => db.Titles.Single(t => t.TmdbId == 1396).CollectionId));

        // Segundo toque: se quita.
        (_, json) = await ToggleJsonAsync(ana, Matrix, "/favoritos/titulo/pelicula/603");
        Assert.False(json.GetProperty("favorito").GetBoolean());
        Assert.Equal(2, app.WithDb(db => db.FavoriteTitles.Count()));
        Assert.Contains(">Favorito<", await ana.GetStringAsync(Matrix));
    }

    [Fact]
    public async Task Pagina_publica_de_favoritos_con_pestanas()
    {
        using var app = new LabFactory();
        var ana = app.Client();
        await ana.RegisterAsync("ana");
        await ana.PostFormAsync(Matrix, "/favoritos/titulo/pelicula/603", []);
        await ana.PostFormAsync("/titulo/serie/1396", "/favoritos/titulo/serie/1396", []);
        await ana.PostFormAsync("/titulo/serie/1429", "/favoritos/titulo/serie/1429", []);

        // Un anónimo ve los favoritos (son públicos), separados por tipo.
        var anon = app.Client();
        var movies = await anon.GetStringAsync("/usuario/ana/favoritos?ver=peliculas");
        Assert.Contains("href=\"/titulo/pelicula/603\"", movies);
        Assert.DoesNotContain("href=\"/titulo/serie/1396\"", movies);

        var series = await anon.GetStringAsync("/usuario/ana/favoritos?ver=series");
        Assert.Contains("href=\"/titulo/serie/1396\"", series);
        Assert.DoesNotContain("href=\"/titulo/serie/1429\"", series); // el anime va aparte

        var anime = await anon.GetStringAsync("/usuario/ana/favoritos?ver=anime");
        Assert.Contains("href=\"/titulo/serie/1429\"", anime);
        Assert.DoesNotContain("href=\"/titulo/serie/1396\"", anime);

        Assert.Contains("/usuario/ana/favoritos", await anon.GetStringAsync("/usuario/ana"));
        Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync("/usuario/nadie/favoritos")).StatusCode);
    }

    [Fact]
    public async Task Favoritos_piden_login_y_token()
    {
        using var app = new LabFactory();
        var anon = app.Client();
        var html = await anon.GetStringAsync(Matrix);
        Assert.Contains("/cuenta/login?returnUrl=%2Ftitulo%2Fpelicula%2F603", html);

        var res = await anon.PostFormAsync(Matrix, "/favoritos/titulo/pelicula/603", []);
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.StartsWith("/cuenta/login", res.Headers.Location?.AbsolutePath ?? res.Headers.Location?.OriginalString);

        var ana = app.Client();
        await ana.RegisterAsync("ana");
        var noToken = await ana.PostAsync("/favoritos/titulo/pelicula/603", new FormUrlEncodedContent([]));
        Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);
        Assert.Equal(0, app.WithDb(db => db.FavoriteTitles.Count()));
    }

    [Fact]
    public async Task Titulo_inexistente_y_tope_de_favoritos()
    {
        using var app = new LabFactory();
        var ana = app.Client();
        await ana.RegisterAsync("ana");
        Assert.Equal(HttpStatusCode.NotFound, (await ana.PostFormAsync(Matrix, "/favoritos/titulo/pelicula/1", [])).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ana.PostFormAsync(Matrix, "/favoritos/titulo/libro/603", [])).StatusCode);

        // Llenar hasta el tope con títulos de relleno.
        app.WithDb(db =>
        {
            var userId = db.Users.Single().Id;
            for (var i = 0; i < FavoritesController.MaxPerUser; i++)
            {
                var t = new Title { TmdbType = TmdbType.Movie, TmdbId = 500_000 + i, Name = $"Relleno {i}", LastSyncedAt = DateTime.UtcNow };
                db.Titles.Add(t);
                db.FavoriteTitles.Add(new FavoriteTitle { UserId = userId, Title = t });
            }
            return db.SaveChanges();
        });

        var (status, json) = await ToggleJsonAsync(ana, Matrix, "/favoritos/titulo/pelicula/603");
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains("máximo", json.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Favoritear_actor_guarda_la_persona_una_sola_vez()
    {
        using var app = new LabFactory();
        var ana = app.Client();
        await ana.RegisterAsync("ana");
        var beto = app.Client();
        await beto.RegisterAsync("beto");

        Assert.Contains(">Favorito<", await ana.GetStringAsync("/persona/6384"));
        var res = await ana.PostFormAsync("/persona/6384", "/favoritos/persona/6384", []);
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal("/persona/6384", res.Headers.Location?.OriginalString);
        var (_, json) = await ToggleJsonAsync(beto, "/persona/6384", "/favoritos/persona/6384");
        Assert.True(json.GetProperty("favorito").GetBoolean());

        // Una sola fila en People aunque la favoriteen dos usuarios.
        var person = app.WithDb(db => db.People.Single());
        Assert.Equal(6384, person.TmdbId);
        Assert.Equal("Keanu Reeves", person.Name);
        Assert.Equal(2, app.WithDb(db => db.FavoritePeople.Count()));
        Assert.Contains("En favoritos", await ana.GetStringAsync("/persona/6384"));

        // Pestaña "Actores" del perfil público.
        var tab = await app.Client().GetStringAsync("/usuario/ana/favoritos?ver=actores");
        Assert.Contains("href=\"/persona/6384\"", tab);
        Assert.Contains("Keanu Reeves", tab);

        // Toggle: se quita. Persona inexistente: 404.
        await ana.PostFormAsync("/persona/6384", "/favoritos/persona/6384", []);
        Assert.Equal(1, app.WithDb(db => db.FavoritePeople.Count()));
        Assert.Equal(HttpStatusCode.NotFound, (await ana.PostFormAsync("/persona/6384", "/favoritos/persona/1", [])).StatusCode);
    }

    [Fact]
    public async Task Borrar_la_cuenta_borra_sus_favoritos_y_se_exportan()
    {
        using var app = new LabFactory();
        var ana = app.Client();
        await ana.RegisterAsync("ana");
        await ana.PostFormAsync(Matrix, "/favoritos/titulo/pelicula/603", []);
        await ana.PostFormAsync("/persona/6384", "/favoritos/persona/6384", []);

        var zip = await ana.GetByteArrayAsync("/cuenta/exportar");
        using (var archive = new System.IO.Compression.ZipArchive(new MemoryStream(zip)))
        {
            using var titles = new StreamReader(archive.GetEntry("favoritos_titulos.csv")!.Open());
            Assert.Contains("pelicula,603,Matrix,no,", await titles.ReadToEndAsync());
            using var people = new StreamReader(archive.GetEntry("favoritos_actores.csv")!.Open());
            Assert.Contains("6384,Keanu Reeves,", await people.ReadToEndAsync());
        }

        app.WithDb(db => db.Users.Where(u => u.UserName == "ana").ExecuteDelete());
        Assert.Equal(0, app.WithDb(db => db.FavoriteTitles.Count()));
        Assert.Equal(0, app.WithDb(db => db.FavoritePeople.Count()));
        Assert.Equal(1, app.WithDb(db => db.Titles.Count(t => t.TmdbId == 603))); // el título y la persona quedan
        Assert.Equal(1, app.WithDb(db => db.People.Count()));
    }
}
