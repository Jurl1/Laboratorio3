using System.Net;
using System.Net.Http.Headers;
using Lab3.Tests.Infrastructure;
using Lab3.Web.Controllers;
using Lab3.Web.Data;
using Lab3.Web.Services.Gemini;
using Microsoft.Extensions.DependencyInjection;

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
    public async Task Si_Gemini_esta_saturado_lo_explica()
    {
        var (app, ana) = await StartAsync();
        using var _ = app;
        app.Gemini.Overloaded = true;

        var html = await UploadAsync(ana, Jpeg());
        Assert.Contains("Gemini está saturado o tardó demasiado en responder (es del lado de Google). Probá de nuevo en un minuto.", html);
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
    public async Task La_lupa_abre_el_popup_en_todas_las_paginas()
    {
        var (app, ana) = await StartAsync();
        using var _ = app;

        foreach (var page in new[] { "/", "/titulo/pelicula/603", "/personas", "/actividad" })
        {
            var html = await ana.GetStringAsync(page);
            Assert.Contains("data-photo-fab", html);
            Assert.Contains("data-bs-target=\"#photo-search-modal\"", html);
            Assert.Contains("Buscar actor con IA", html);
            Assert.Contains("name=\"foto\"", html);   // desde la PC
            Assert.Contains("name=\"url\"", html);    // desde una URL
        }

        // Sin sesión: la lupa está, y el popup explica y manda a iniciar sesión.
        var anon = await app.Client().GetStringAsync("/titulo/pelicula/603");
        Assert.Contains("data-photo-fab", anon);
        Assert.Contains("Iniciá sesión para usarla", anon);
        Assert.Contains("/cuenta/login?returnUrl=%2Ftitulo%2Fpelicula%2F603", anon);
        Assert.DoesNotContain("name=\"url\"", anon);
    }

    [Fact]
    public async Task Sin_key_de_Gemini_el_popup_avisa()
    {
        var (app, ana) = await StartAsync();
        using var _ = app;
        app.Gemini.IsConfigured = false;

        var home = await ana.GetStringAsync("/");
        Assert.Contains("data-photo-unavailable", home);
        Assert.DoesNotContain("name=\"url\"", home);
        Assert.Contains("La búsqueda por foto no está disponible en este momento.", await ana.GetStringAsync(Page));
        await PostAsync(ana, Jpeg());
        Assert.Equal(0, app.Gemini.Calls);
    }

    private static async Task<HttpResponseMessage> PostUrlAsync(HttpClient c, string url)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(await c.GetTokenAsync(Page)), "__RequestVerificationToken" },
            { new StringContent(url), "url" },
        };
        return await c.PostAsync(Page, form);
    }

    [Fact]
    public async Task Busca_con_la_url_de_una_imagen()
    {
        var (app, ana) = await StartAsync();
        using var _ = app;
        app.RemoteImages.Images["https://imagenes.example.com/keanu.jpg"] = Jpeg(5);

        var html = await (await PostUrlAsync(ana, "https://imagenes.example.com/keanu.jpg")).Content.ReadAsStringAsync();
        Assert.Contains("Lo más probable", html);
        Assert.Contains("href=\"/persona/6384\"", html);
        Assert.Equal("image/jpeg", app.Gemini.LastMimeType);
        Assert.Equal(1, app.WithDb(db => db.PhotoSearches.Count()));
    }

    [Theory]
    [InlineData("https://imagenes.example.com/no-existe.jpg", "No pudimos descargar la imagen de esa URL.")]
    [InlineData("ftp://imagenes.example.com/keanu.jpg", "La URL tiene que empezar con http:// o https://.")]
    [InlineData("no es una url", "La URL tiene que empezar con http:// o https://.")]
    [InlineData("https://imagenes.example.com/pagina.html", "Esa URL no lleva a una imagen JPG, PNG o WebP.")]
    public async Task Errores_de_la_url(string url, string message)
    {
        var (app, ana) = await StartAsync();
        using var _ = app;
        app.RemoteImages.Images["https://imagenes.example.com/pagina.html"] = "<html>hola</html>"u8.ToArray();

        var html = await (await PostUrlAsync(ana, url)).Content.ReadAsStringAsync();
        Assert.Contains(System.Net.WebUtility.HtmlEncode(message), html);
        Assert.Equal(0, app.Gemini.Calls);
        Assert.Equal(0, app.WithDb(db => db.PhotoSearches.Count()));
    }

    [Fact]
    public async Task Desde_el_popup_devuelve_solo_el_resultado()
    {
        var (app, ana) = await StartAsync();
        using var _ = app;
        var form = new MultipartFormDataContent { { new StringContent(await ana.GetTokenAsync("/")), "__RequestVerificationToken" } };
        var file = new ByteArrayContent(Jpeg());
        file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(file, "foto", "foto.jpg");
        var req = new HttpRequestMessage(HttpMethod.Post, Page) { Content = form };
        req.Headers.Add(PhotoSearchController.PartialHeader, "1");

        var html = await (await ana.SendAsync(req)).Content.ReadAsStringAsync();
        Assert.Contains("Lo más probable", html);
        Assert.Contains("href=\"/persona/6384\"", html);
        Assert.DoesNotContain("<html", html);           // sin el layout: se inserta en el popup
        Assert.DoesNotContain("data-photo-fab", html);
    }

    [Fact]
    public async Task El_motivo_tecnico_solo_lo_ve_el_admin()
    {
        var (app, ana) = await StartAsync();
        using var _ = app;
        app.Gemini.Unavailable = true; // FakeGemini: "Gemini: se terminó la cuota."

        var html = await UploadAsync(ana, Jpeg());
        Assert.Contains(PhotoSearchController.UnavailableMessage, html);
        Assert.DoesNotContain("data-photo-error-detail", html);

        using (var scope = app.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<ApplicationUser>>();
            await users.AddToRoleAsync((await users.FindByNameAsync("ana"))!, Lab3.Web.Services.Roles.Admin);
        }
        var admin = app.Client();
        await LoginAsync(admin, "ana");
        html = await UploadAsync(admin, Jpeg(2));
        Assert.Contains("data-photo-error-detail", html);
        Assert.Contains("se terminó la cuota", html);
    }

    private static async Task LoginAsync(HttpClient c, string user)
    {
        var res = await c.PostFormAsync("/cuenta/login", "/cuenta/login", new() { ["Login"] = user, ["Password"] = "clave-segura-123", ["RememberMe"] = "false" });
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
    }

    [Fact]
    public async Task Sin_foto_ni_url_pide_una()
    {
        var (app, ana) = await StartAsync();
        using var _ = app;
        var form = new MultipartFormDataContent { { new StringContent(await ana.GetTokenAsync(Page)), "__RequestVerificationToken" } };
        var html = await (await ana.PostAsync(Page, form)).Content.ReadAsStringAsync();
        Assert.Contains("Elegí una foto o pegá la URL de una imagen.", html);
        Assert.Equal(0, app.Gemini.Calls);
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
