using System.Net;
using System.Net.Http.Json;
using Lab3.Tests.Infrastructure;
using Lab3.Web.Data;

namespace Lab3.Tests;

/// <summary>Marcar episodios como vistos (✓ por episodio y por temporada).</summary>
public class WatchTests
{
    private const string Season1 = "/titulo/serie/1396/temporada/1";

    private static async Task<HttpResponseMessage> Watch(HttpClient c, string token, object body)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/visto") { Content = JsonContent.Create(body) };
        req.Headers.Add("RequestVerificationToken", token);
        return await c.SendAsync(req);
    }

    private sealed record WatchResponse(bool Visto, int Vistos, int Total);

    [Fact]
    public async Task Marcar_y_desmarcar_un_episodio()
    {
        using var app = new LabFactory();
        var a = app.Client();
        await a.RegisterAsync("ana");
        var token = await a.GetTokenAsync(Season1);

        // Botones: solo en los episodios ya emitidos (el 3 es "futuro").
        var html = await a.GetStringAsync(Season1);
        Assert.Contains("data-watch-toggle", html);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(html, "data-watch-toggle").Count);
        Assert.Contains("Viste <strong class=\"text-warning\" data-watched-count>0</strong> de 2", html);

        var data = await (await Watch(a, token, new { tmdbId = 1396, temporada = 1, episodio = 1, visto = true })).Content.ReadFromJsonAsync<WatchResponse>();
        Assert.True(data!.Visto);
        Assert.Equal(1, data.Vistos);
        Assert.Equal(2, data.Total);

        // La serie pasa a "Viendo" en la watchlist.
        Assert.Equal(BookmarkStatus.Viendo, app.WithDb(db => db.Bookmarks.Single().Status));

        html = await a.GetStringAsync(Season1);
        Assert.Contains("is-watched", html);
        Assert.Contains("data-watched-count>1</strong>", html);
        var seriesPage = await a.GetStringAsync("/titulo/serie/1396");
        Assert.Contains("✓ 1/3 vistos", seriesPage);
        // Total de la serie: temporadas 1 (3) + 2 (1); los especiales no cuentan.
        Assert.Contains("Viste <strong class=\"text-warning\">1 de 4</strong> episodios", seriesPage);
        Assert.Contains("✓ Visto", await a.GetStringAsync(Season1 + "/episodio/1"));

        // Marcar dos veces no duplica; desmarcar lo saca.
        await Watch(a, token, new { tmdbId = 1396, temporada = 1, episodio = 1, visto = true });
        Assert.Equal(1, app.WithDb(db => db.EpisodeWatches.Count()));
        data = await (await Watch(a, token, new { tmdbId = 1396, temporada = 1, episodio = 1, visto = false })).Content.ReadFromJsonAsync<WatchResponse>();
        Assert.Equal(0, data!.Vistos);
    }

    [Fact]
    public async Task Marcar_la_temporada_entera_solo_lo_emitido()
    {
        using var app = new LabFactory();
        var a = app.Client();
        await a.RegisterAsync("ana");
        var token = await a.GetTokenAsync(Season1);

        var data = await (await Watch(a, token, new { tmdbId = 1396, temporada = 1, visto = true })).Content.ReadFromJsonAsync<WatchResponse>();
        Assert.Equal(2, data!.Vistos); // el episodio 3 todavía no salió
        Assert.Equal(2, app.WithDb(db => db.EpisodeWatches.Count()));
        Assert.Contains("Desmarcar temporada", await a.GetStringAsync(Season1));

        data = await (await Watch(a, token, new { tmdbId = 1396, temporada = 1, visto = false })).Content.ReadFromJsonAsync<WatchResponse>();
        Assert.Equal(0, data!.Vistos);
    }

    [Fact]
    public async Task Validaciones()
    {
        using var app = new LabFactory();
        var a = app.Client();
        await a.RegisterAsync("ana");
        var token = await a.GetTokenAsync(Season1);

        Assert.Equal(HttpStatusCode.BadRequest, (await Watch(a, token, new { tmdbId = 1396, temporada = 1, episodio = 3, visto = true })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Watch(a, token, new { tmdbId = 1396, temporada = 1, episodio = 99, visto = true })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Watch(a, token, new { tmdbId = 1396, temporada = 9, episodio = 1, visto = true })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Watch(a, "", new { tmdbId = 1396, temporada = 1, episodio = 1, visto = true })).StatusCode);

        // Anónimo: sin botones y la API pide login.
        var anon = app.Client();
        Assert.DoesNotContain("data-watch-toggle", await anon.GetStringAsync(Season1));
    }
}
