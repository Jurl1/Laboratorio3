using System.Net;
using Lab3.Tests.Infrastructure;
using Lab3.Web.Services.Catalog;

namespace Lab3.Tests;

/// <summary>Fase 9: series largas (temporadas enormes, nombres en otros idiomas, sin imágenes).</summary>
public class LongSeriesTests
{
    private const string Maruko = "/titulo/serie/57775";
    private const string Season99 = Maruko + "/temporada/99";

    [Theory]
    [InlineData("Episodio 12", true)]
    [InlineData("Episode 3", true)]
    [InlineData("Capítulo 4", true)]
    [InlineData("", true)]
    [InlineData(null, true)]
    [InlineData("Piloto", false)]
    [InlineData("Episodio especial de Navidad", false)]
    public void Nombres_genericos(string? name, bool generic) => Assert.Equal(generic, TmdbMapper.IsGenericName(name));

    [Fact]
    public void Codigo_de_idioma_original()
    {
        Assert.Null(TmdbMapper.OriginalLanguageCode("es"));
        Assert.Equal("ja-JP", TmdbMapper.OriginalLanguageCode("ja"));
        Assert.Equal("en-US", TmdbMapper.OriginalLanguageCode("en"));
        Assert.Equal("ko-KR", TmdbMapper.OriginalLanguageCode("ko"));
    }

    [Fact]
    public async Task Temporada_larga_paginada_de_a_50()
    {
        using var app = new LabFactory();
        var client = app.Client();

        var page1 = await client.GetStringAsync(Season99);
        Assert.Contains("Episodios 1–50 de 120", page1);
        Assert.Contains("href=\"" + Season99 + "/episodio/50\"", page1);
        Assert.DoesNotContain("href=\"" + Season99 + "/episodio/51\"", page1);
        Assert.Contains("?pagina=3", page1);
        // Años de la temporada y nombre con año en el selector.
        Assert.Contains("1995–2026", page1);
        Assert.Contains("Temporada 99 · 1995", page1);

        var page3 = await client.GetStringAsync(Season99 + "?pagina=3");
        Assert.Contains("Episodios 101–120 de 120", page3);
        Assert.Contains("href=\"" + Season99 + "/episodio/120\"", page3);

        // Página fuera de rango: la última.
        Assert.Contains("Episodios 101–120 de 120", await client.GetStringAsync(Season99 + "?pagina=99"));
    }

    [Fact]
    public async Task Titulo_en_espanol_y_subtitulo_en_japones()
    {
        using var app = new LabFactory();
        var html = await app.Client().GetStringAsync(Season99);

        // El episodio 1 tiene nombre en español; el 2 solo "Episodio 2" → se usa el inglés.
        Assert.Contains(">Maruko va a la playa</h2>", html);
        Assert.Contains(">Maruko Goes to the Beach 2</h2>", html);
        Assert.DoesNotContain(">Episodio 2</h2>", html);
        // Subtítulo en el idioma original.
        Assert.Contains("lang=\"ja\">まる子、海へ行く 1<", html);
        Assert.Contains("lang=\"ja\">まる子、海へ行く 2<", html);
        // Sinopsis vacía en español → la de inglés.
        Assert.Contains("Maruko and her family, part 2.", html);
    }

    [Fact]
    public async Task Sin_imagen_del_episodio_usa_el_fondo_de_la_serie()
    {
        using var app = new LabFactory();
        var html = await app.Client().GetStringAsync(Season99);
        Assert.Contains("https://image.tmdb.org/t/p/w300/maruko-bg.jpg\" alt=\"\" loading=\"lazy\" class=\"is-fallback\"", html);
        Assert.Contains("episode-still-code\">T99 E1<", html);
    }

    [Fact]
    public async Task Buscar_episodio_por_numero_o_nombre()
    {
        using var app = new LabFactory();
        var client = app.Client();

        var res = await client.GetAsync(Season99 + "?q=7");
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal(Season99 + "/episodio/7", res.Headers.Location!.OriginalString);

        // "Beach 11": el 11 y del 110 al 119.
        var html = await client.GetStringAsync(Season99 + "?q=Beach%2011");
        Assert.Contains("Episodios 1–11 de 11", html);
        Assert.Contains("/episodio/115\"", html);
        Assert.DoesNotContain("/episodio/12\"", html);

        Assert.Contains("No hay episodios que coincidan", await client.GetStringAsync(Season99 + "?q=zzzz"));
    }

    [Fact]
    public async Task Idiomas_extra_solo_cuando_hacen_falta_y_cacheados()
    {
        using var app = new LabFactory();
        var client = app.Client();

        // Anime: español + inglés (hay nombres genéricos) + japonés (subtítulo).
        await client.GetStringAsync(Season99);
        await client.GetStringAsync(Season99 + "?pagina=2");
        Assert.Equal(["default", "en-US", "ja-JP"], app.Tmdb.SeasonLanguages);

        // Serie en inglés: un solo pedido extra sirve de respaldo y de subtítulo.
        app.Tmdb.SeasonLanguages.Clear();
        await client.GetStringAsync("/titulo/serie/1396/temporada/1");
        Assert.Equal(["default", "en-US"], app.Tmdb.SeasonLanguages);
    }

    [Fact]
    public async Task Episodio_con_subtitulo_original_y_creditos()
    {
        using var app = new LabFactory();
        var html = await app.Client().GetStringAsync("/titulo/serie/1396/temporada/1/episodio/1");

        Assert.Contains("<h1 class=\"h2 fw-bold mb-1\">Piloto</h1>", html);
        Assert.Contains("lang=\"en\">Pilot<", html);
        Assert.Contains("Dirección", html);
        Assert.Contains("Vince Gilligan", html);
        Assert.Contains("Krazy-8", html);
        // El director de fotografía no es "Dirección".
        Assert.DoesNotContain("Michael Slovis", html);
    }

    [Fact]
    public async Task Orden_alternativo_por_episode_group()
    {
        using var app = new LabFactory();
        var client = app.Client();
        const string group = Maruko + "/grupo/5b11ba820e0a265abe00a0ab";

        // La temporada ofrece el orden alternativo.
        Assert.Contains("value=\"" + group + "\"", await client.GetStringAsync(Season99));

        var part1 = await client.GetStringAsync(group);
        Assert.Contains("Por año", part1);
        Assert.Contains("/episodio/2\"", part1);
        Assert.DoesNotContain("/episodio/3\"", part1);

        var part2 = await client.GetStringAsync(group + "?parte=2");
        Assert.Contains("/episodio/3\"", part2);
        Assert.Contains("/episodio/4\"", part2);

        // Grupo inexistente o de otra serie: 404.
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Maruko + "/grupo/ffffffffffffffffffffffff")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/titulo/serie/1396/grupo/5b11ba820e0a265abe00a0ab")).StatusCode);
    }

    [Fact]
    public async Task Detalle_de_la_serie_muestra_el_proximo_episodio()
    {
        using var app = new LabFactory();
        var html = await app.Client().GetStringAsync(Maruko);
        Assert.Contains("Próximo episodio", html);
        Assert.Contains("T99 E121", html);
        Assert.Contains("4 de enero de 2099", html);
    }
}
