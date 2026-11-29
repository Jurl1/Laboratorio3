using System.Text.RegularExpressions;
using Lab3.Tests.Infrastructure;
using Lab3.Web.Data;
using Lab3.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace Lab3.Tests;

/// <summary>
/// Regresión: el tag helper solo agrega el anti-forgery token si el form NO tiene action explícito.
/// Todo &lt;form method="post"&gt; tiene que traer su propio token (si no, el POST da 400).
/// </summary>
public partial class FormTokenTests
{
    [GeneratedRegex("<form\\b[^>]*method=\"post\"[^>]*>[\\s\\S]*?</form>", RegexOptions.IgnoreCase)]
    private static partial Regex PostForm();

    private static void AssertAllFormsHaveTokens(string html, string page)
    {
        var forms = PostForm().Matches(html);
        Assert.True(forms.Count > 0, $"{page}: no hay formularios POST para revisar");
        foreach (Match f in forms)
        {
            var open = f.Value[..f.Value.IndexOf('>')];
            Assert.True(f.Value.Contains("name=\"__RequestVerificationToken\""), $"{page}: form sin anti-forgery token: {open}");
        }
    }

    [Fact]
    public async Task Todos_los_formularios_POST_tienen_token()
    {
        using var app = new LabFactory();
        var ana = app.Client();
        await ana.RegisterAsync("ana");
        await ana.PostFormAsync("/titulo/pelicula/603/review", "/titulo/pelicula/603/review",
            new() { ["Rating"] = "9", ["Body"] = "Una obra maestra del cine.", ["HasSpoilers"] = "false" });
        await ana.PostFormAsync("/listas", "/listas", new() { ["Name"] = "Favoritas", ["IsPublic"] = "true" });
        await ana.PostFormAsync("/titulo/pelicula/603", "/listas/agregar", new() { ["Tipo"] = "pelicula", ["TmdbId"] = "603", ["ListId"] = app.WithDb(db => db.UserLists.Single().Id).ToString() });
        await ana.PostFormAsync("/titulo/pelicula/603", "/diario", new() { ["tipo"] = "pelicula", ["tmdbId"] = "603" });
        var reviewId = app.WithDb(db => db.Reviews.Single().Id);
        await ana.PostFormAsync($"/reviews/{reviewId}", $"/reviews/{reviewId}/comentarios", new() { ["Body"] = "Mi propio comentario." });
        var listId = app.WithDb(db => db.UserLists.Single().Id);

        var beto = app.Client();
        await beto.RegisterAsync("beto");

        var pages = new (HttpClient Client, string Url)[]
        {
            (ana, "/"),
            (ana, "/titulo/pelicula/603"),
            (ana, "/titulo/pelicula/603/review"),
            (ana, "/titulo/serie/1396/temporada/1/episodio/1/review"),
            (ana, "/cuenta/perfil"),
            (ana, "/cuenta/importar"),
            (ana, "/cuenta/borrar"),
            (ana, "/listas"),
            (ana, $"/listas/{listId}"),
            (ana, "/diario"),
            (ana, $"/reviews/{reviewId}"),
            (beto, "/usuario/ana"),
            (beto, $"/reportar?tipo=review&id={reviewId}"),
        };
        foreach (var (client, url) in pages)
            AssertAllFormsHaveTokens(await client.GetStringAsync(url), url);

        // Panel de admin.
        using (var scope = app.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            await users.AddToRoleAsync((await users.FindByNameAsync("beto"))!, Roles.Admin);
        }
        var admin = app.Client();
        await admin.PostFormAsync("/cuenta/login", "/cuenta/login", new() { ["Login"] = "beto", ["Password"] = "clave-segura-123" });
        await admin.PostFormAsync($"/reportar?tipo=review&id={reviewId}", "/reportar", new() { ["Tipo"] = "review", ["Id"] = reviewId.ToString(), ["Reason"] = "Spam" });
        AssertAllFormsHaveTokens(await admin.GetStringAsync("/admin/reportes"), "/admin/reportes");
        AssertAllFormsHaveTokens(await admin.GetStringAsync("/admin/usuarios"), "/admin/usuarios");
    }

    [Fact]
    public async Task Salir_funciona_con_el_token_del_formulario()
    {
        using var app = new LabFactory();
        var c = app.Client();
        await c.RegisterAsync("ana");
        var html = await c.GetStringAsync("/");
        // Token tomado del propio form de logout (no del meta tag).
        var form = Regex.Match(html, "<form[^>]*action=\"/cuenta/logout\"[\\s\\S]*?</form>").Value;
        var token = Regex.Match(form, "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"").Groups[1].Value;
        Assert.NotEmpty(token);
        var res = await c.PostAsync("/cuenta/logout", new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = System.Net.WebUtility.HtmlDecode(token) }));
        Assert.Equal(System.Net.HttpStatusCode.Redirect, res.StatusCode);
        Assert.DoesNotContain("/notificaciones", await c.GetStringAsync("/"));
    }
}
