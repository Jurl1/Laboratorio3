using System.Net;
using Lab3.Tests.Infrastructure;
using Lab3.Web.Data;
using Lab3.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lab3.Tests;

/// <summary>Fase 17: denuncias, panel de admin, ocultar, suspender.</summary>
public class ModerationTests
{
    private const string Matrix = "/titulo/pelicula/603";

    private static Dictionary<string, string> Review(int rating, string body) => new()
    {
        ["Rating"] = rating.ToString(), ["Body"] = body, ["HasSpoilers"] = "false",
    };

    /// <summary>Crea un usuario admin y devuelve un cliente logueado con el rol ya en la cookie.</summary>
    private static async Task<HttpClient> AdminAsync(LabFactory app)
    {
        await app.Client().RegisterAsync("moderadora");
        using (var scope = app.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await users.FindByNameAsync("moderadora");
            await users.AddToRoleAsync(user!, Roles.Admin);
        }
        var admin = app.Client();
        var res = await admin.PostFormAsync("/cuenta/login", "/cuenta/login", new() { ["Login"] = "moderadora", ["Password"] = "clave-segura-123" });
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        return admin;
    }

    private static async Task<(HttpClient Author, int ReviewId)> ReviewByAnaAsync(LabFactory app)
    {
        var ana = app.Client();
        await ana.RegisterAsync("ana");
        await ana.PostFormAsync(Matrix + "/review", Matrix + "/review", Review(2, "Comprá mis cursos en www.spam.example"));
        return (ana, app.WithDb(db => db.Reviews.Single().Id));
    }

    [Fact]
    public async Task Denunciar_una_vez_y_no_lo_propio()
    {
        using var app = new LabFactory();
        var (ana, reviewId) = await ReviewByAnaAsync(app);
        var beto = app.Client();
        await beto.RegisterAsync("beto");

        var form = $"/reportar?tipo=review&id={reviewId}";
        Assert.Contains("Comprá mis cursos", await beto.GetStringAsync(form));
        var res = await beto.PostFormAsync(form, "/reportar", new() { ["Tipo"] = "review", ["Id"] = reviewId.ToString(), ["Reason"] = "Spam", ["ReturnUrl"] = Matrix });
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal(Matrix, res.Headers.Location!.OriginalString);
        await beto.PostFormAsync(form, "/reportar", new() { ["Tipo"] = "review", ["Id"] = reviewId.ToString(), ["Reason"] = "Spam" });
        Assert.Equal(1, app.WithDb(db => db.Reports.Count()));

        // La autora no puede denunciarse a sí misma.
        Assert.Equal(HttpStatusCode.BadRequest, (await ana.GetAsync(form)).StatusCode);
        // Y un anónimo tiene que entrar.
        Assert.Equal(HttpStatusCode.Redirect, (await app.Client().GetAsync(form)).StatusCode);
    }

    [Fact]
    public async Task Solo_admins_entran_al_panel()
    {
        using var app = new LabFactory();
        var user = app.Client();
        await user.RegisterAsync("comun");
        Assert.Equal(HttpStatusCode.Redirect, (await user.GetAsync("/admin")).StatusCode);

        var admin = await AdminAsync(app);
        var html = await admin.GetStringAsync("/admin");
        Assert.Contains("Panel de admin", html);
        Assert.Contains("Denuncias pendientes", html);
    }

    [Fact]
    public async Task Ocultar_review_la_saca_de_todos_lados_y_se_puede_deshacer()
    {
        using var app = new LabFactory();
        var (ana, reviewId) = await ReviewByAnaAsync(app);
        var beto = app.Client();
        await beto.RegisterAsync("beto");
        await beto.PostFormAsync($"/reportar?tipo=review&id={reviewId}", "/reportar", new() { ["Tipo"] = "review", ["Id"] = reviewId.ToString(), ["Reason"] = "Spam" });

        var admin = await AdminAsync(app);
        Assert.Contains("Comprá mis cursos", await admin.GetStringAsync("/admin/reportes"));
        var reportId = app.WithDb(db => db.Reports.Single().Id);
        await admin.PostFormAsync("/admin/reportes", $"/admin/reportes/{reportId}/resolver", new() { ["accion"] = "ocultar" });

        var page = await app.Client().GetStringAsync(Matrix);
        Assert.DoesNotContain("Comprá mis cursos", page);
        Assert.Contains("Comunidad Lab3 · <span data-community-count>0</span>", page); // tampoco cuenta en el promedio
        Assert.DoesNotContain("Comprá mis cursos", await app.Client().GetStringAsync("/"));
        Assert.NotNull(app.WithDb(db => db.Reports.Single().ResolvedAt));
        Assert.Single(app.WithDb(db => db.ModerationLogs.ToList()));

        // La autora puede editar sin chocar con el índice único (la review sigue oculta).
        var res = await ana.PostFormAsync(Matrix + "/review", Matrix + "/review", Review(3, "Edité mi review, ya sin publicidad."));
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal(1, app.WithDb(db => db.Reviews.IgnoreQueryFilters().Count()));

        // Deshacer.
        await admin.PostFormAsync("/admin/reportes?resueltas=true", $"/admin/contenido/review/{reviewId}/mostrar", []);
        Assert.Contains("Edité mi review", await app.Client().GetStringAsync(Matrix));
    }

    [Fact]
    public async Task Marcar_spoiler_y_borrar()
    {
        using var app = new LabFactory();
        var (_, reviewId) = await ReviewByAnaAsync(app);
        var beto = app.Client();
        await beto.RegisterAsync("beto");
        await beto.PostFormAsync($"/reportar?tipo=review&id={reviewId}", "/reportar", new() { ["Tipo"] = "review", ["Id"] = reviewId.ToString(), ["Reason"] = "SpoilerSinMarcar" });
        var admin = await AdminAsync(app);
        var reportId = app.WithDb(db => db.Reports.Single().Id);

        await admin.PostFormAsync("/admin/reportes", $"/admin/reportes/{reportId}/resolver", new() { ["accion"] = "spoiler" });
        Assert.True(app.WithDb(db => db.Reviews.Single().HasSpoilers));

        // Otra denuncia y borrar.
        var carla = app.Client();
        await carla.RegisterAsync("carla");
        await carla.PostFormAsync($"/reportar?tipo=review&id={reviewId}", "/reportar", new() { ["Tipo"] = "review", ["Id"] = reviewId.ToString(), ["Reason"] = "Ofensivo" });
        var second = app.WithDb(db => db.Reports.Single(r => r.ResolvedAt == null).Id);
        await admin.PostFormAsync("/admin/reportes", $"/admin/reportes/{second}/resolver", new() { ["accion"] = "borrar" });
        Assert.Equal(0, app.WithDb(db => db.Reviews.IgnoreQueryFilters().Count()));
    }

    [Fact]
    public async Task Suspender_y_reactivar_usuario()
    {
        using var app = new LabFactory();
        await app.Client().RegisterAsync("troll");
        var admin = await AdminAsync(app);
        var trollId = app.WithDb(db => db.Users.Single(u => u.UserName == "troll").Id);

        Assert.Contains("troll", await admin.GetStringAsync("/admin/usuarios?q=tro"));
        await admin.PostFormAsync("/admin/usuarios", $"/admin/usuarios/{trollId}/suspender", []);

        var c = app.Client();
        var res = await c.PostFormAsync("/cuenta/login", "/cuenta/login", new() { ["Login"] = "troll", ["Password"] = "clave-segura-123" });
        Assert.Contains("Tu cuenta está suspendida", await res.Content.ReadAsStringAsync());

        await admin.PostFormAsync("/admin/usuarios", $"/admin/usuarios/{trollId}/reactivar", []);
        res = await c.PostFormAsync("/cuenta/login", "/cuenta/login", new() { ["Login"] = "troll", ["Password"] = "clave-segura-123" });
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);

        // Un admin no se puede suspender.
        var adminId = app.WithDb(db => db.Users.Single(u => u.UserName == "moderadora").Id);
        await admin.PostFormAsync("/admin/usuarios", $"/admin/usuarios/{adminId}/suspender", []);
        Assert.Null(app.WithDb(db => db.Users.Single(u => u.Id == adminId).LockoutEnd));
    }
}
