using System.Net;
using System.Net.Http.Json;
using Lab3.Tests.Infrastructure;
using Lab3.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Lab3.Tests;

/// <summary>Fase 14: listas propias, diario y "Lo que se viene".</summary>
public class ListsTests
{
    private const string Matrix = "/titulo/pelicula/603";

    [Fact]
    public async Task Crear_lista_agregar_ordenar_notas_y_quitar()
    {
        using var app = new LabFactory();
        var a = app.Client();
        await a.RegisterAsync("ana");

        // Nueva lista desde la página del título.
        var res = await a.PostFormAsync(Matrix, "/listas/agregar", new() { ["Tipo"] = "pelicula", ["TmdbId"] = "603", ["NewListName"] = "Ciencia ficción favorita" });
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        var listId = app.WithDb(db => db.UserLists.Single().Id);

        // Agregar otro título a la lista existente (y repetir no duplica).
        await a.PostFormAsync("/titulo/serie/1396", "/listas/agregar", new() { ["Tipo"] = "serie", ["TmdbId"] = "1396", ["ListId"] = listId.ToString() });
        await a.PostFormAsync("/titulo/serie/1396", "/listas/agregar", new() { ["Tipo"] = "serie", ["TmdbId"] = "1396", ["ListId"] = listId.ToString() });
        Assert.Equal(2, app.WithDb(db => db.UserListItems.Count()));

        var html = await a.GetStringAsync($"/listas/{listId}");
        Assert.True(html.IndexOf(">Matrix<", StringComparison.Ordinal) < html.IndexOf(">Breaking Bad<", StringComparison.Ordinal));

        // Subir Breaking Bad al primer lugar.
        var bbId = app.WithDb(db => db.Titles.Single(t => t.TmdbId == 1396).Id);
        await a.PostFormAsync($"/listas/{listId}", $"/listas/{listId}/mover", new() { ["titleId"] = bbId.ToString(), ["dir"] = "arriba" });
        html = await a.GetStringAsync($"/listas/{listId}");
        Assert.True(html.IndexOf(">Breaking Bad<", StringComparison.Ordinal) < html.IndexOf(">Matrix<", StringComparison.Ordinal));

        // Nota y quitar.
        await a.PostFormAsync($"/listas/{listId}", $"/listas/{listId}/nota", new() { ["titleId"] = bbId.ToString(), ["note"] = "La mejor serie" });
        Assert.Contains("La mejor serie", await app.Client().GetStringAsync($"/listas/{listId}"));
        await a.PostFormAsync($"/listas/{listId}", $"/listas/{listId}/quitar", new() { ["titleId"] = bbId.ToString() });
        Assert.Equal(1, app.WithDb(db => db.UserListItems.Count()));
        Assert.Equal(0, app.WithDb(db => db.UserListItems.Single().Position));
    }

    [Fact]
    public async Task Listas_privadas_no_las_ve_nadie_mas()
    {
        using var app = new LabFactory();
        var a = app.Client();
        await a.RegisterAsync("ana");
        await a.PostFormAsync("/listas", "/listas", new() { ["Name"] = "Secreta", ["IsPublic"] = "false" });
        await a.PostFormAsync("/listas", "/listas", new() { ["Name"] = "Pública", ["IsPublic"] = "true" });
        var secret = app.WithDb(db => db.UserLists.Single(l => l.Name == "Secreta").Id);

        Assert.Equal(HttpStatusCode.OK, (await a.GetAsync($"/listas/{secret}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await app.Client().GetAsync($"/listas/{secret}")).StatusCode);

        var publicLists = await app.Client().GetStringAsync("/usuario/ana/listas");
        Assert.Contains("Pública", publicLists);
        Assert.DoesNotContain("Secreta", publicLists);

        // Otro usuario no puede editar ni borrar.
        var b = app.Client();
        await b.RegisterAsync("beto");
        Assert.Equal(HttpStatusCode.NotFound, (await b.PostFormAsync("/", $"/listas/{secret}/borrar", [])).StatusCode);
    }

    [Fact]
    public async Task Diario_anota_y_marca_visto()
    {
        using var app = new LabFactory();
        var a = app.Client();
        await a.RegisterAsync("ana");

        var res = await a.PostFormAsync(Matrix, "/diario", new() { ["tipo"] = "pelicula", ["tmdbId"] = "603", ["fecha"] = "2026-11-20", ["reVisto"] = "true" });
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        var log = app.WithDb(db => db.WatchLogs.Single());
        Assert.Equal(new DateOnly(2026, 11, 20), log.WatchedOn);
        Assert.True(log.IsRewatch);
        Assert.Equal(BookmarkStatus.Visto, app.WithDb(db => db.Bookmarks.Single().Status));

        var diary = await a.GetStringAsync("/diario");
        Assert.Contains("Matrix", diary);
        Assert.Contains("La volví a ver", diary);

        // Fecha futura y título sin estrenar: no.
        await a.PostFormAsync(Matrix, "/diario", new() { ["tipo"] = "pelicula", ["tmdbId"] = "603", ["fecha"] = "2099-01-01" });
        await a.PostFormAsync("/titulo/pelicula/1000", "/diario", new() { ["tipo"] = "pelicula", ["tmdbId"] = "1000" });
        Assert.Equal(1, app.WithDb(db => db.WatchLogs.Count()));
    }

    [Fact]
    public async Task Lo_que_se_viene_con_estrenos_y_proximos_episodios()
    {
        using var app = new LabFactory();
        var a = app.Client();
        await a.RegisterAsync("ana");
        var token = await a.GetTokenAsync("/");

        async Task Save(string tipo, int id, string status)
        {
            var req = new HttpRequestMessage(HttpMethod.Post, "/api/bookmarks") { Content = JsonContent.Create(new { tipo, tmdbId = id, status }) };
            req.Headers.Add("RequestVerificationToken", token);
            (await a.SendAsync(req)).EnsureSuccessStatusCode();
        }
        await Save("pelicula", 1000, "Pendiente");   // se estrena en 2099
        await Save("serie", 57775, "Viendo");        // próximo episodio T99 E121
        await Save("pelicula", 603, "Pendiente");    // ya estrenada: no aparece

        var html = await a.GetStringAsync("/proximamente");
        Assert.Contains("Película del futuro", html);
        Assert.Contains("T99 E121", html);
        Assert.DoesNotContain(">Matrix<", html);
    }

    [Fact]
    public async Task Detalle_muestra_el_formulario_de_listas_y_diario()
    {
        using var app = new LabFactory();
        var a = app.Client();
        await a.RegisterAsync("ana");
        var html = await a.GetStringAsync(Matrix);
        Assert.Contains("Listas personalizadas y diario", html);
        Assert.Contains("action=\"/listas/agregar\"", html);
        Assert.Contains("action=\"/diario\"", html);
        Assert.DoesNotContain("Listas personalizadas y diario", await app.Client().GetStringAsync(Matrix));
    }
}
