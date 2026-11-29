using System.Net;
using Lab3.Tests.Infrastructure;

namespace Lab3.Tests;

/// <summary>Fase 12: personas y reparto completo.</summary>
public class PeopleTests
{
    [Fact]
    public async Task Pagina_de_persona_con_bio_de_respaldo_y_filmografia()
    {
        using var app = new LabFactory();
        var html = await app.Client().GetStringAsync("/persona/6384");

        Assert.Contains("Keanu Reeves", html);
        Assert.Contains("Keanu Charles Reeves is a Canadian actor.", html); // biografía en inglés de respaldo
        Assert.Contains("2 de septiembre de 1964", html);
        Assert.Contains("https://www.imdb.com/name/nm0000206/", html);
        Assert.Contains("John Wick", html);
        Assert.Contains("Actuación", html);
        Assert.Contains("Dirección", html); // equipo agrupado por departamento, traducido
        Assert.Contains("Man of Tai Chi", html);
        // Sin duplicados en la filmografía.
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "<td>\\s*<a class=\"link-body-emphasis fw-semibold\" href=\"/titulo/pelicula/603\""));
    }

    [Fact]
    public async Task Persona_inexistente_da_404()
    {
        using var app = new LabFactory();
        Assert.Equal(HttpStatusCode.NotFound, (await app.Client().GetAsync("/persona/1")).StatusCode);
    }

    [Fact]
    public async Task El_reparto_lleva_a_cada_persona_y_al_reparto_completo()
    {
        using var app = new LabFactory();
        var client = app.Client();
        var detail = await client.GetStringAsync("/titulo/pelicula/603");
        Assert.Contains("href=\"/persona/6384\"", detail);
        Assert.Contains("href=\"/titulo/pelicula/603/reparto\"", detail);

        var credits = await client.GetStringAsync("/titulo/pelicula/603/reparto");
        Assert.Contains("Laurence Fishburne", credits);
        Assert.Contains("Morpheus", credits);
        // Mismo nombre en dos departamentos, con el rol traducido.
        Assert.Contains("Lana Wachowski", credits);
        Assert.Contains("Guion", credits);
    }

    [Fact]
    public async Task Busqueda_tiene_pestana_personas()
    {
        using var app = new LabFactory();
        var html = await app.Client().GetStringAsync("/buscar?q=matrix&tab=personas");
        Assert.Contains("href=\"/persona/6384\"", html);
        Assert.Contains("Personas <span class=\"badge text-bg-secondary\">1</span>", html);
    }

    [Fact]
    public async Task Personas_populares()
    {
        using var app = new LabFactory();
        var res = await app.Client().GetAsync("/personas");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("person/popular", app.Tmdb.ListCalls[^1].Path);
    }
}
