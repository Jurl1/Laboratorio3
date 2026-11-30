using System.Net;
using Lab3.Tests.Infrastructure;
using Lab3.Web.Services.Catalog;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace Lab3.Tests;

/// <summary>Fase 10: explorar listas y filtros.</summary>
public class ExploreTests
{
    private static readonly DateOnly Today = new(2026, 11, 29);

    private static ExploreQuery Q(string qs) =>
        ExploreQuery.Parse(new QueryCollection(Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(qs)));

    [Theory]
    [InlineData("tipo=pelicula&lista=popular", "movie/popular", 500)]
    [InlineData("tipo=pelicula&lista=top", "movie/top_rated", 5)]
    [InlineData("tipo=pelicula&lista=tendencias-hoy", "trending/movie/day", 500)]
    [InlineData("tipo=serie&lista=emision-hoy", "tv/airing_today", 500)]
    [InlineData("tipo=serie&lista=emision", "tv/on_the_air", 500)]
    [InlineData("tipo=anime&lista=top", "discover/tv", 5)]
    [InlineData("tipo=anime&lista=peliculas", "discover/movie", 500)]
    public void Listas_fijas_van_al_endpoint_correcto(string qs, string path, int maxPages)
    {
        var (p, _, max) = ExploreService.BuildRequest(Q(qs), Today, "AR");
        Assert.Equal(path, p);
        Assert.Equal(maxPages, max);
    }

    [Fact]
    public void En_cines_y_proximos_son_de_Argentina()
    {
        var (_, query, _) = ExploreService.BuildRequest(Q("tipo=pelicula&lista=cines"), Today, "AR");
        Assert.Equal("AR", query["region"]);
    }

    [Fact]
    public void Proximos_estrenos_excluye_lo_ya_estrenado_y_reestrenos()
    {
        var (path, query, _) = ExploreService.BuildRequest(Q("tipo=pelicula&lista=proximos"), Today, "AR");
        Assert.Equal("discover/movie", path); // movie/upcoming trae reestrenos
        Assert.Equal("2026-11-30", query["primary_release_date.gte"]);
        Assert.Equal("popularity.desc", query["sort_by"]);
    }

    [Fact]
    public void Anime_en_emision_usa_la_semana_actual()
    {
        var (_, query, _) = ExploreService.BuildRequest(Q("tipo=anime&lista=emision"), Today, "AR");
        Assert.Equal("16", query["with_genres"]);
        Assert.Equal("210024", query["with_keywords"]);
        Assert.Equal("2026-11-22", query["air_date.gte"]);
        Assert.Equal("2026-12-06", query["air_date.lte"]);
    }

    [Fact]
    public void Filtros_arman_el_discover()
    {
        var q = Q("tipo=pelicula&genero=28&genero=878&desde=1990&hasta=1999&min=7&plataforma=8&plataforma=1899&idioma=en&durmax=150&orden=puntaje");
        var (path, p, _) = ExploreService.BuildRequest(q, Today, "AR");

        Assert.Equal("discover/movie", path);
        Assert.Equal("28,878", p["with_genres"]);
        Assert.Equal("1990-01-01", p["primary_release_date.gte"]);
        Assert.Equal("1999-12-31", p["primary_release_date.lte"]);
        Assert.Equal("7", p["vote_average.gte"]);
        Assert.Equal("100", p["vote_count.gte"]); // mínimo de votos automático al ordenar por puntaje
        Assert.Equal("8|1899", p["with_watch_providers"]);
        Assert.Equal("AR", p["watch_region"]);
        Assert.Equal("en", p["with_original_language"]);
        Assert.Equal("150", p["with_runtime.lte"]);
        Assert.Equal("vote_average.desc", p["sort_by"]);
    }

    [Fact]
    public void Filtros_de_series_y_anime()
    {
        var (path, p, _) = ExploreService.BuildRequest(Q("tipo=anime&genero=35&desde=2020&orden=estreno"), Today, "AR");
        Assert.Equal("discover/tv", path);
        Assert.Equal("16,35", p["with_genres"]);
        Assert.Equal("210024", p["with_keywords"]);
        Assert.Equal("2020-01-01", p["first_air_date.gte"]);
        Assert.Equal("first_air_date.desc", p["sort_by"]);
        // Ordenar por estreno no muestra lo que todavía no salió.
        Assert.Equal("2026-11-29", p["first_air_date.lte"]);
    }

    [Fact]
    public void Parametros_invalidos_se_ignoran()
    {
        var q = Q("tipo=xxx&lista=borrar&genero=abc&genero=-3&desde=99999&min=50&idioma=zz&orden=drop&pagina=9999");
        Assert.Equal(ExploreKind.Pelicula, q.Kind);
        Assert.Equal("popular", q.List);
        Assert.Empty(q.Genres);
        Assert.Null(q.FromYear);
        Assert.Null(q.MinRating);
        Assert.Null(q.Language);
        Assert.Null(q.Sort);
        Assert.Equal(1, q.Page);
        Assert.False(q.HasFilters);
    }

    [Fact]
    public async Task Top_100_muestra_puestos_y_corta_en_5_paginas()
    {
        using var app = new LabFactory();
        var client = app.Client();

        var html = await client.GetStringAsync("/explorar?tipo=pelicula&lista=top");
        Assert.Contains("Películas · Top 100", html);
        Assert.Contains(">#1<", html);
        Assert.Contains("Página 1 de 5", html);
        Assert.Contains("Próximos estrenos", html); // pestañas con acentos bien codificados
        Assert.Equal("movie/top_rated", app.Tmdb.ListCalls[^1].Path);

        html = await client.GetStringAsync("/explorar?tipo=pelicula&lista=top&pagina=3");
        Assert.Contains(">#41<", html);
        // Más allá de la página 5: se queda en la 5.
        await client.GetStringAsync("/explorar?tipo=pelicula&lista=top&pagina=40");
        Assert.Equal("5", app.Tmdb.ListCalls[^1].Query["page"]);
    }

    [Fact]
    public async Task Filtros_desde_la_url_y_paneles()
    {
        using var app = new LabFactory();
        var html = await app.Client().GetStringAsync("/explorar?tipo=pelicula&genero=878&plataforma=8&orden=puntaje");

        Assert.Contains("Películas: Ciencia ficción", html);
        Assert.Contains("value=\"878\" id=\"g-878\" checked", html);
        Assert.Contains("alt=\"Netflix\"", html);
        var call = app.Tmdb.ListCalls[^1];
        Assert.Equal("discover/movie", call.Path);
        Assert.Equal("878", call.Query["with_genres"]);
        Assert.Equal("8", call.Query["with_watch_providers"]);
    }

    [Fact]
    public async Task Resultados_se_cachean()
    {
        using var app = new LabFactory();
        var client = app.Client();
        await client.GetStringAsync("/explorar?tipo=serie&lista=popular");
        await client.GetStringAsync("/explorar?tipo=serie&lista=popular");
        Assert.Single(app.Tmdb.ListCalls);
    }

    [Fact]
    public async Task Top_Lab3_ordena_con_promedio_bayesiano()
    {
        using var app = new LabFactory();
        // Breaking Bad: tres 9. Ataque a los titanes: un solo 10 (no debería ganar).
        for (var i = 0; i < 3; i++)
        {
            var c = app.Client();
            await c.RegisterAsync($"user{i}");
            await c.PostFormAsync("/titulo/serie/1396/review", "/titulo/serie/1396/review",
                new() { ["Rating"] = "9", ["Body"] = "Excelente de punta a punta.", ["HasSpoilers"] = "false" });
            if (i == 0)
                await c.PostFormAsync("/titulo/serie/1429/review", "/titulo/serie/1429/review",
                    new() { ["Rating"] = "10", ["Body"] = "La mejor de todas, sin dudas.", ["HasSpoilers"] = "false" });
        }

        var series = await app.Client().GetStringAsync("/explorar?tipo=serie&lista=comunidad");
        Assert.Contains("Breaking Bad", series);
        Assert.Contains(">#1<", series);
        Assert.Contains("3 votos", series);
        // El anime va en su propio ranking.
        Assert.DoesNotContain("Ataque a los titanes", series);
        Assert.Contains("Ataque a los titanes", await app.Client().GetStringAsync("/explorar?tipo=anime&lista=comunidad"));
    }

    [Fact]
    public async Task Sin_TMDB_muestra_aviso()
    {
        using var app = new LabFactory();
        app.Tmdb.Fail = true;
        var res = await app.Client().GetAsync("/explorar?tipo=pelicula&lista=popular");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Contains("El catálogo no está disponible", await res.Content.ReadAsStringAsync());
    }
}
