using System.Net;
using Lab3.Tests.Infrastructure;
using Lab3.Web.Data;
using Lab3.Web.Services.Catalog;
using Lab3.Web.Services.Tmdb;

namespace Lab3.Tests;

/// <summary>Fase 13: ficha técnica, sagas, keywords y galería.</summary>
public class FactsTests
{
    [Fact]
    public void Clasificacion_de_Argentina_y_si_no_de_EEUU()
    {
        var m = FakeTmdb.Matrix();
        Assert.Equal("13", FactsMapper.Certification(m, TmdbType.Movie, "AR"));
        m.ReleaseDates = new() { Results = [new() { Iso = "US", ReleaseDates = [new() { Certification = "R" }] }] };
        Assert.Equal("R (EE. UU.)", FactsMapper.Certification(m, TmdbType.Movie, "AR"));
        m.ReleaseDates = null;
        Assert.Null(FactsMapper.Certification(m, TmdbType.Movie, "AR"));

        var tv = new TmdbItem { ContentRatings = new() { Results = [new() { Iso = "AR", Rating = "16" }] } };
        Assert.Equal("16", FactsMapper.Certification(tv, TmdbType.Tv, "AR"));
    }

    [Fact]
    public async Task Ficha_tecnica_saga_y_keywords_en_el_detalle()
    {
        using var app = new LabFactory();
        var html = await app.Client().GetStringAsync("/titulo/pelicula/603");

        Assert.Contains("Ficha técnica", html);
        Assert.Contains("Estrenada", html);
        Assert.Contains("US$ 63.000.000", html);
        Assert.Contains("US$ 463.517.383", html);
        Assert.Contains("Warner Bros. Pictures", html);
        Assert.Contains("Estados Unidos", html);
        Assert.Contains("href=\"/coleccion/2344\"", html);
        Assert.Contains("href=\"/explorar?tipo=pelicula&keyword=1\"", html);
        Assert.Contains("href=\"/titulo/pelicula/603/imagenes\"", html);
    }

    [Fact]
    public async Task Saga_en_orden_con_mi_progreso()
    {
        using var app = new LabFactory();
        var a = app.Client();
        await a.RegisterAsync("ana");
        await a.PostFormAsync("/titulo/pelicula/603/review", "/titulo/pelicula/603/review",
            new() { ["Rating"] = "9", ["Body"] = "", ["HasSpoilers"] = "false" });

        var html = await a.GetStringAsync("/coleccion/2344");
        Assert.Contains("Matrix: Colección", html);
        // En orden de estreno: 1999 antes que 2003.
        Assert.True(html.IndexOf(">Matrix<", StringComparison.Ordinal) < html.IndexOf(">Matrix Reloaded<", StringComparison.Ordinal));
        Assert.Contains("Viste <strong class=\"text-warning\">1 de 2</strong>", html);
        Assert.Contains("✓ Vista", html);

        Assert.Equal(HttpStatusCode.NotFound, (await a.GetAsync("/coleccion/1")).StatusCode);
    }

    [Fact]
    public async Task Galeria_de_imagenes()
    {
        using var app = new LabFactory();
        var html = await app.Client().GetStringAsync("/titulo/pelicula/603/imagenes");
        Assert.Contains("https://image.tmdb.org/t/p/original/fondo1.jpg", html);
        Assert.Contains("Pósters <span class=\"badge text-bg-secondary\">2</span>", html);
    }
}
