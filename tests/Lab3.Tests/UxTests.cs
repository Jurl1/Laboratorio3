using System.Net.Http.Json;
using System.Text.Json;
using Lab3.Tests.Infrastructure;

namespace Lab3.Tests;

/// <summary>Fase 18: autocompletado, recomendaciones, tema, pósters responsive.</summary>
public class UxTests
{
    [Fact]
    public async Task Sugerencias_del_buscador()
    {
        using var app = new LabFactory();
        var client = app.Client();

        var items = await client.GetFromJsonAsync<JsonElement[]>("/api/sugerencias?q=matrix");
        Assert.Contains(items!, i => i.GetProperty("label").GetString() == "Matrix" && i.GetProperty("url").GetString() == "/titulo/pelicula/603");
        Assert.Contains(items!, i => i.GetProperty("url").GetString() == "/persona/6384");

        Assert.Empty((await client.GetFromJsonAsync<JsonElement[]>("/api/sugerencias?q=m"))!);
        app.Tmdb.Fail = true;
        Assert.Empty((await client.GetFromJsonAsync<JsonElement[]>("/api/sugerencias?q=otra-cosa"))!);

        // El buscador del navbar tiene el autocompletado activado.
        Assert.Contains("data-suggest", await client.GetStringAsync("/acerca"));
    }

    [Fact]
    public async Task Recomendaciones_y_seguir_viendo_en_el_home()
    {
        using var app = new LabFactory();
        var a = app.Client();
        await a.RegisterAsync("ana");
        await a.PostFormAsync("/titulo/pelicula/603/review", "/titulo/pelicula/603/review",
            new() { ["Rating"] = "9", ["Body"] = "", ["HasSpoilers"] = "false" });
        var token = await a.GetTokenAsync("/");
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/bookmarks") { Content = JsonContent.Create(new { tipo = "serie", tmdbId = 1396, status = "Viendo" }) };
        req.Headers.Add("RequestVerificationToken", token);
        (await a.SendAsync(req)).EnsureSuccessStatusCode();

        var home = await a.GetStringAsync("/");
        Assert.Contains("Porque le diste 9 a <span class=\"text-warning\">Matrix</span>", home);
        Assert.Contains("Matrix Reloaded", home);
        Assert.Contains("Seguir viendo", home);

        // Un anónimo no ve filas personales.
        var anon = await app.Client().GetStringAsync("/");
        Assert.DoesNotContain("Porque le diste", anon);
        Assert.DoesNotContain("Seguir viendo", anon);
    }

    [Fact]
    public async Task Tema_claro_y_oscuro_con_cookie()
    {
        using var app = new LabFactory();
        var c = app.Client();
        Assert.Contains("data-bs-theme=\"dark\"", await c.GetStringAsync("/"));

        var res = await c.PostFormAsync("/", "/tema", new() { ["volver"] = "/acerca" });
        Assert.Equal("/acerca", res.Headers.Location!.OriginalString);
        Assert.Contains("data-bs-theme=\"light\"", await c.GetStringAsync("/"));

        // Una URL externa en "volver" no se sigue.
        res = await c.PostFormAsync("/", "/tema", new() { ["volver"] = "https://malo.example" });
        Assert.Equal("/", res.Headers.Location!.OriginalString);
        Assert.Contains("data-bs-theme=\"dark\"", await c.GetStringAsync("/"));
    }

    [Fact]
    public async Task Posters_con_srcset()
    {
        using var app = new LabFactory();
        var html = await app.Client().GetStringAsync("/");
        Assert.Contains("https://image.tmdb.org/t/p/w185/matrix.jpg 185w", html);
        Assert.Contains("https://image.tmdb.org/t/p/w500/matrix.jpg 500w", html);
    }
}
