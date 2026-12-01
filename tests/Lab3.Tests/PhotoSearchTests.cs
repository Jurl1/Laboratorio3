using System.Net;
using System.Net.Http.Headers;
using Lab3.Tests.Infrastructure;
using Lab3.Web.Controllers;
using Lab3.Web.Data;
using Lab3.Web.Services.Gemini;

namespace Lab3.Tests;

/// <summary>PLAN-3 fase 22: buscar actor por foto (Gemini falso + TMDB falso).</summary>
public class PhotoSearchTests
{
    private const string Page = "/personas/buscar-por-foto";

    private static byte[] Jpeg(byte seed = 1)
    {
        var bytes = new byte[200];
        bytes[0] = 0xFF; bytes[1] = 0xD8; bytes[2] = 0xFF; bytes[3] = 0xE0;
        for (var i = 4; i < bytes.Length; i++) bytes[i] = (byte)(i * seed);
        return bytes;
    }

    private static async Task<string> UploadAsync(HttpClient c, byte[] bytes, string fileName = "foto.jpg", string contentType = "image/jpeg")
    {
        var res = await PostAsync(c, bytes, fileName, contentType);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return await res.Content.ReadAsStringAsync();
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient c, byte[] bytes, string fileName = "foto.jpg", string contentType = "image/jpeg", bool withToken = true)
    {
        var form = new MultipartFormDataContent();
        if (withToken) form.Add(new StringContent(await c.GetTokenAsync(Page)), "__RequestVerificationToken");
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(file, "foto", fileName);
        return await c.PostAsync(Page, form);
    }

    private static async Task<(LabFactory App, HttpClient Ana)> StartAsync()
    {
        var app = new LabFactory();
        var ana = app.Client();
        await ana.RegisterAsync("ana");
        return (app, ana);
    }

    [Fact]
    public async Task Muestra_el_actor_mas_probable_con_alternativas()
    {
        var (app, ana) = await StartAsync();
        using var _ = app;
        app.Gemini.Next = new([new("Keanu Reeves", 0.92), new("Laurence Fishburne", 0.5)]);

        var html = await UploadAsync(ana, Jpeg());

        Assert.Equal("image/jpeg", app.Gemini.LastMimeType);
        Assert.Contains("Lo más probable", html);
        Assert.Contains("href=\"/persona/6384\"", html);
        Assert.Contains("Confianza alta", html);
        Assert.Contains("También podría ser", html);
        Assert.Contains("Laurence Fishburne", html);
        Assert.Contains("Confianza media", html);
        Assert.Contains("/favoritos/persona/6384", html); // se puede favoritear desde el resultado
        Assert.DoesNotContain("data-photo-error", html);

        // Solo queda el hash de la foto, con el actor elegido. No se escribe ningún archivo.
        var search = app.WithDb(db => db.PhotoSearches.Single());
        Assert.Equal(64, search.ImageHash.Length);
        Assert.Equal(app.WithDb(db => db.People.Single(p => p.TmdbId == 6384).Id), search.MatchedPersonId);
        Assert.False(Directory.Exists(app.AvatarDir) && Directory.EnumerateFiles(app.AvatarDir).Any());
    }

    [Fact]
    public async Task Con_confianza_baja_igual_muestra_el_resultado()
    {
        var (app, ana) = await StartAsync();
        using var _ = app;
        app.Gemini.Next = new([new("Keanu Reeves", 0.2)]);

        var html = await UploadAsync(ana, Jpeg());
        Assert.Contains("Confianza baja", html);
        Assert.Contains("Puede no ser correcto.", html);
    }

    public static TheoryData<string, ActorGuess> SinResultado => new()
    {
        { "lista vacía", new([]) },
        { "bloqueado", new([], "SAFETY") },
        { "una directora, no un actor", new([new("Lana Wachowski", 0.9)]) },
        { "nombre que TMDB no tiene", new([new("Persona Inventada", 0.9)]) },
    };

    [Theory]
    [MemberData(nameof(SinResultado))]
    public async Task Sin_nada_pertinente_pide_otra_foto(string caso, ActorGuess guess)
    {
        var (app, ana) = await StartAsync();
        using var _ = app;
        app.Gemini.Next = guess;

        var html = await UploadAsync(ana, Jpeg());
        Assert.True(html.Contains("Gemini no pudo detectar un actor famoso. Probá con otra foto."), caso);
        Assert.Contains("Probar con otra foto", html);
        Assert.Equal(1, app.WithDb(db => db.PhotoSearches.Count())); // Gemini se llamó: cuenta para el tope
        Assert.Null(app.WithDb(db => db.PhotoSearches.Single().MatchedPersonId));
    }

    [Fact]
    public async Task Si_Gemini_no_responde_avisa_y_no_cuenta()
    {
        var (app, ana) = await StartAsync();
        using var _ = app;
        app.Gemini.Unavailable = true;

        var html = await UploadAsync(ana, Jpeg());
        Assert.Contains(PhotoSearchController.UnavailableMessage, html);
        Assert.DoesNotContain("Gemini no pudo detectar", html);
        Assert.Equal(0, app.WithDb(db => db.PhotoSearches.Count()));
    }

    [Fact]
    public async Task Valida_el_contenido_real_y_el_tamano_de_la_foto()
    {
        var (app, ana) = await StartAsync();
        using var _ = app;

        var html = await UploadAsync(ana, "<svg onload=alert(1)>"u8.ToArray(), "foto.jpg", "image/jpeg");
        Assert.Contains("La foto tiene que ser JPG, PNG o WebP.", html);

        var big = new byte[PhotoSearchController.MaxBytes + 1];
        big[0] = 0xFF; big[1] = 0xD8; big[2] = 0xFF;
        html = await UploadAsync(ana, big);
        Assert.Contains("La foto tiene que pesar hasta 4 MB.", html);

        Assert.Equal(0, app.Gemini.Calls);
        Assert.Equal(0, app.WithDb(db => db.PhotoSearches.Count()));
    }

    [Fact]
    public async Task Pide_login_y_token()
    {
        using var app = new LabFactory();
        var anon = app.Client();
        var res = await anon.GetAsync(Page);
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Contains("/cuenta/login", res.Headers.Location?.OriginalString);

        var ana = app.Client();
        await ana.RegisterAsync("ana");
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(ana, Jpeg(), withToken: false)).StatusCode);
        Assert.Equal(0, app.Gemini.Calls);
    }

    [Fact]
    public async Task La_misma_foto_no_vuelve_a_llamar_a_Gemini()
    {
        var (app, ana) = await StartAsync();
        using var _ = app;

        await UploadAsync(ana, Jpeg(1));
        await UploadAsync(ana, Jpeg(1));
        Assert.Equal(1, app.Gemini.Calls);
        await UploadAsync(ana, Jpeg(3));
        Assert.Equal(2, app.Gemini.Calls);
        Assert.Equal(3, app.WithDb(db => db.PhotoSearches.Count()));
    }

    [Fact]
    public async Task Tope_diario_por_usuario()
    {
        var (app, ana) = await StartAsync();
        using var _ = app;
        app.WithDb(db =>
        {
            var userId = db.Users.Single().Id;
            for (var i = 0; i < 20; i++)
                db.PhotoSearches.Add(new PhotoSearch { UserId = userId, ImageHash = new string('a', 64), CreatedAt = DateTime.UtcNow.AddHours(-1) });
            // Una de ayer no cuenta.
            db.PhotoSearches.Add(new PhotoSearch { UserId = userId, ImageHash = new string('b', 64), CreatedAt = DateTime.UtcNow.AddHours(-30) });
            return db.SaveChanges();
        });

        Assert.Contains("Usaste 20 de 20 búsquedas", await ana.GetStringAsync(Page));
        var html = await UploadAsync(ana, Jpeg());
        Assert.Contains("Llegaste al límite de búsquedas por foto de hoy.", html);
        Assert.Equal(0, app.Gemini.Calls);
    }

    [Fact]
    public async Task Sin_key_de_Gemini_la_funcion_no_aparece()
    {
        var (app, ana) = await StartAsync();
        using var _ = app;
        app.Gemini.IsConfigured = false;

        Assert.Contains("La búsqueda por foto no está disponible en este momento.", await ana.GetStringAsync(Page));
        Assert.DoesNotContain(Page, await ana.GetStringAsync("/personas"));
        Assert.DoesNotContain(Page, await ana.GetStringAsync("/buscar?q=matrix"));

        app.Gemini.IsConfigured = true;
        Assert.Contains(Page, await ana.GetStringAsync("/personas"));
        Assert.Contains(Page, await ana.GetStringAsync("/buscar?q=matrix"));
    }

    [Fact]
    public async Task Marca_si_el_actor_ya_es_favorito()
    {
        var (app, ana) = await StartAsync();
        using var _ = app;
        await ana.PostFormAsync("/persona/6384", "/favoritos/persona/6384", []);

        var html = await UploadAsync(ana, Jpeg());
        Assert.Contains("En favoritos", html);
    }
}
