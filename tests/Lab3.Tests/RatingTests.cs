using System.Net;
using System.Net.Http.Json;
using Lab3.Tests.Infrastructure;

namespace Lab3.Tests;

/// <summary>Fase 11: puntuar sin review, distribución, orden y paginación de reviews.</summary>
public class RatingTests
{
    private const string Matrix = "/titulo/pelicula/603";

    private static async Task<HttpResponseMessage> Rate(HttpClient c, string token, object body)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/puntaje") { Content = JsonContent.Create(body) };
        req.Headers.Add("RequestVerificationToken", token);
        return await c.SendAsync(req);
    }

    private sealed record RatingResponse(int? Puntaje, double? Promedio, int Votos);

    [Fact]
    public async Task Puntuar_con_un_click_y_quitar()
    {
        using var app = new LabFactory();
        var a = app.Client();
        await a.RegisterAsync("ana");
        var token = await a.GetTokenAsync(Matrix);

        var res = await Rate(a, token, new { tipo = "pelicula", tmdbId = 603, puntaje = 8 });
        var data = await res.Content.ReadFromJsonAsync<RatingResponse>();
        Assert.Equal(8, data!.Puntaje);
        Assert.Equal(8, data.Promedio);
        Assert.Equal(1, data.Votos);

        // Cambiar el puntaje no duplica.
        await Rate(a, token, new { tipo = "pelicula", tmdbId = 603, puntaje = 6 });
        Assert.Equal(6, app.WithDb(db => db.Reviews.Single().Rating));
        Assert.Equal("", app.WithDb(db => db.Reviews.Single().Body));

        // El detalle muestra "Tu puntaje" y no lista una review vacía.
        var html = await a.GetStringAsync(Matrix);
        Assert.Contains("Tu puntaje", html);
        Assert.Contains("Escribir una review", html);
        Assert.DoesNotContain("review-card", html);

        // Quitar.
        data = await (await Rate(a, token, new { tipo = "pelicula", tmdbId = 603, puntaje = (int?)null })).Content.ReadFromJsonAsync<RatingResponse>();
        Assert.Equal(0, data!.Votos);
        Assert.Equal(0, app.WithDb(db => db.Reviews.Count()));
    }

    [Fact]
    public async Task No_se_quita_el_puntaje_de_una_review_con_texto()
    {
        using var app = new LabFactory();
        var a = app.Client();
        await a.RegisterAsync("ana");
        await a.PostFormAsync(Matrix + "/review", Matrix + "/review", new() { ["Rating"] = "9", ["Body"] = "Una obra maestra del cine.", ["HasSpoilers"] = "false" });

        var res = await Rate(a, await a.GetTokenAsync(Matrix), new { tipo = "pelicula", tmdbId = 603, puntaje = (int?)null });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Equal(1, app.WithDb(db => db.Reviews.Count()));
    }

    [Fact]
    public async Task Puntuar_episodios_y_validaciones()
    {
        using var app = new LabFactory();
        var a = app.Client();
        await a.RegisterAsync("ana");
        var token = await a.GetTokenAsync(Matrix);

        Assert.Equal(HttpStatusCode.OK, (await Rate(a, token, new { tipo = "serie", tmdbId = 1396, puntaje = 9, temporada = 1, episodio = 1 })).StatusCode);
        Assert.Equal(1, app.WithDb(db => db.Reviews.Count(r => r.EpisodeId != null)));
        Assert.Contains("data-my-rating=\"9\"", await a.GetStringAsync("/titulo/serie/1396/temporada/1"));

        // Episodio sin emitir, puntaje fuera de rango, película con episodio, sin token.
        Assert.Equal(HttpStatusCode.BadRequest, (await Rate(a, token, new { tipo = "serie", tmdbId = 1396, puntaje = 9, temporada = 1, episodio = 3 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Rate(a, token, new { tipo = "pelicula", tmdbId = 603, puntaje = 11 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Rate(a, token, new { tipo = "pelicula", tmdbId = 603, puntaje = 5, temporada = 1, episodio = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Rate(a, "", new { tipo = "pelicula", tmdbId = 603, puntaje = 5 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Rate(a, token, new { tipo = "pelicula", tmdbId = 1000, puntaje = 5 })).StatusCode); // sin estrenar
    }

    [Fact]
    public async Task Formulario_sin_texto_guarda_solo_puntaje()
    {
        using var app = new LabFactory();
        var a = app.Client();
        await a.RegisterAsync("ana");
        var res = await a.PostFormAsync(Matrix + "/review", Matrix + "/review", new() { ["Rating"] = "7", ["Body"] = "", ["HasSpoilers"] = "false" });
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal(7, app.WithDb(db => db.Reviews.Single().Rating));
    }

    [Fact]
    public async Task Distribucion_promedio_y_orden_de_reviews()
    {
        using var app = new LabFactory();
        var ratings = new[] { (10, "Perfecta, la mejor de todas."), (4, "Sobrevalorada, se hace larga."), (8, "") };
        for (var i = 0; i < ratings.Length; i++)
        {
            var c = app.Client();
            await c.RegisterAsync($"user{i}");
            await c.PostFormAsync(Matrix + "/review", Matrix + "/review",
                new() { ["Rating"] = ratings[i].Item1.ToString(), ["Body"] = ratings[i].Item2, ["HasSpoilers"] = i == 0 ? "true" : "false" });
        }

        var html = await app.Client().GetStringAsync(Matrix);
        // Promedio con los tres puntajes (incluido el que no tiene texto): (10+4+8)/3 = 7,3.
        Assert.Contains("7,3", html);
        Assert.Contains("3 puntajes", html);
        // Solo se listan las dos con texto.
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(html, "class=\"card review-card").Count);
        Assert.Contains("w-pct-35", html); // 1 de 3 ≈ 33 % → barra de 35

        // Orden por puntaje más bajo: primero el 4.
        var low = await app.Client().GetStringAsync(Matrix + "?orden=bajo");
        Assert.True(low.IndexOf("Sobrevalorada", StringComparison.Ordinal) < low.IndexOf("Perfecta", StringComparison.Ordinal));

        // Ocultar spoilers.
        var noSpoilers = await app.Client().GetStringAsync(Matrix + "?sinSpoilers=true");
        Assert.DoesNotContain("Perfecta, la mejor", noSpoilers);
        Assert.Contains("Sobrevalorada", noSpoilers);
    }

    [Fact]
    public async Task Reviews_paginadas_de_a_20()
    {
        using var app = new LabFactory();
        for (var i = 0; i < 22; i++)
        {
            var c = app.Client();
            await c.RegisterAsync($"user{i:00}");
            await c.PostFormAsync(Matrix + "/review", Matrix + "/review",
                new() { ["Rating"] = "7", ["Body"] = $"Review número {i:00} de prueba.", ["HasSpoilers"] = "false" });
        }

        var page1 = await app.Client().GetStringAsync(Matrix + "?orden=recientes");
        Assert.Equal(20, System.Text.RegularExpressions.Regex.Matches(page1, "class=\"card review-card").Count);
        Assert.Contains("1 de 2", page1);
        var page2 = await app.Client().GetStringAsync(Matrix + "?orden=recientes&rpagina=2");
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(page2, "class=\"card review-card").Count);
    }
}
