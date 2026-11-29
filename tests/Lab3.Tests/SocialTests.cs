using System.Net;
using Lab3.Tests.Infrastructure;
using Lab3.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Lab3.Tests;

/// <summary>Fase 15: seguir, actividad, comentarios y notificaciones.</summary>
public class SocialTests
{
    private const string Matrix = "/titulo/pelicula/603";

    private static Dictionary<string, string> Review(int rating, string body) => new()
    {
        ["Rating"] = rating.ToString(), ["Body"] = body, ["HasSpoilers"] = "false",
    };

    [Fact]
    public async Task Seguir_dejar_de_seguir_y_actividad()
    {
        using var app = new LabFactory();
        var ana = app.Client();
        await ana.RegisterAsync("ana");
        var beto = app.Client();
        await beto.RegisterAsync("beto");
        var carla = app.Client();
        await carla.RegisterAsync("carla");
        await beto.PostFormAsync(Matrix + "/review", Matrix + "/review", Review(9, "Beto opina que es genial."));
        await carla.PostFormAsync(Matrix + "/review", Matrix + "/review", Review(5, "Carla opina distinto."));

        // Ana sigue a Beto.
        var res = await ana.PostFormAsync("/usuario/beto", "/usuario/beto/seguir", []);
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        var profile = await app.Client().GetStringAsync("/usuario/beto");
        Assert.Contains("<strong class=\"text-body\">1</strong> seguidores", profile);
        Assert.Contains("Siguiendo ✓", await ana.GetStringAsync("/usuario/beto"));
        Assert.Contains("ana", await app.Client().GetStringAsync("/usuario/beto/seguidores"));

        // Actividad: solo lo de los que sigo.
        var feed = await ana.GetStringAsync("/actividad");
        Assert.Contains("Beto opina que es genial.", feed);
        Assert.DoesNotContain("Carla opina distinto.", feed);

        // Beto recibió la notificación.
        Assert.Contains("empezó a seguirte", await beto.GetStringAsync("/notificaciones"));

        // Dejar de seguir; y uno no se puede seguir a sí mismo.
        await ana.PostFormAsync("/usuario/beto", "/usuario/beto/seguir", []);
        Assert.Equal(0, app.WithDb(db => db.UserFollows.Count()));
        Assert.Equal(HttpStatusCode.BadRequest, (await ana.PostFormAsync("/usuario/ana", "/usuario/ana/seguir", [])).StatusCode);
    }

    [Fact]
    public async Task Comentar_borrar_y_notificar()
    {
        using var app = new LabFactory();
        var ana = app.Client();
        await ana.RegisterAsync("ana");
        await ana.PostFormAsync(Matrix + "/review", Matrix + "/review", Review(9, "Una obra maestra del cine."));
        var reviewId = app.WithDb(db => db.Reviews.Single().Id);

        var beto = app.Client();
        await beto.RegisterAsync("beto");
        var thread = $"/reviews/{reviewId}";
        var res = await beto.PostFormAsync(thread, $"{thread}/comentarios", new() { ["Body"] = "Coincido <b>totalmente</b>." });
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);

        var html = await app.Client().GetStringAsync(thread);
        Assert.Contains("Coincido &lt;b&gt;totalmente&lt;/b&gt;.", html); // texto plano escapado
        Assert.Contains("💬 1 comentario", await app.Client().GetStringAsync(Matrix));

        // Notificación a la autora; ver la página la marca como leída.
        Assert.Contains("comentó tu review", await ana.GetStringAsync("/notificaciones"));
        Assert.Null(app.WithDb(db => db.Notifications.FirstOrDefault(n => n.ReadAt == null)));

        // Ana no puede borrar el comentario de Beto; Beto sí.
        var commentId = app.WithDb(db => db.ReviewComments.Single().Id);
        Assert.Equal(HttpStatusCode.Forbidden, (await ana.PostFormAsync(thread, $"/comentarios/{commentId}/borrar", [])).StatusCode);
        await beto.PostFormAsync(thread, $"/comentarios/{commentId}/borrar", []);
        Assert.Equal(0, app.WithDb(db => db.ReviewComments.Count()));

        // Vacío no se guarda.
        await beto.PostFormAsync(thread, $"{thread}/comentarios", new() { ["Body"] = " " });
        Assert.Equal(0, app.WithDb(db => db.ReviewComments.Count()));
    }

    [Fact]
    public async Task Likes_notifican_sin_repetirse()
    {
        using var app = new LabFactory();
        var ana = app.Client();
        await ana.RegisterAsync("ana");
        await ana.PostFormAsync(Matrix + "/review", Matrix + "/review", Review(9, "Una obra maestra del cine."));
        var reviewId = app.WithDb(db => db.Reviews.Single().Id);

        var beto = app.Client();
        await beto.RegisterAsync("beto");
        var token = await beto.GetTokenAsync(Matrix);
        for (var i = 0; i < 3; i++) // like, quitar, like
        {
            var req = new HttpRequestMessage(HttpMethod.Post, $"/api/reviews/{reviewId}/like");
            req.Headers.Add("RequestVerificationToken", token);
            (await beto.SendAsync(req)).EnsureSuccessStatusCode();
        }
        Assert.Equal(1, app.WithDb(db => db.Notifications.Count(n => n.Type == NotificationType.Like)));
        Assert.Contains("notification-count", await ana.GetStringAsync("/"));
    }

    [Fact]
    public async Task Comentario_denunciado_y_ocultado()
    {
        using var app = new LabFactory();
        var ana = app.Client();
        await ana.RegisterAsync("ana");
        await ana.PostFormAsync(Matrix + "/review", Matrix + "/review", Review(9, "Una obra maestra del cine."));
        var reviewId = app.WithDb(db => db.Reviews.Single().Id);
        var beto = app.Client();
        await beto.RegisterAsync("beto");
        await beto.PostFormAsync($"/reviews/{reviewId}", $"/reviews/{reviewId}/comentarios", new() { ["Body"] = "Comentario agresivo." });
        var commentId = app.WithDb(db => db.ReviewComments.Single().Id);

        var res = await ana.PostFormAsync($"/reportar?tipo=comentario&id={commentId}", "/reportar",
            new() { ["Tipo"] = "comentario", ["Id"] = commentId.ToString(), ["Reason"] = "Ofensivo" });
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);

        // Ocultarlo (como haría un admin) lo saca del hilo.
        app.WithDb(db =>
        {
            db.ReviewComments.Single().IsHidden = true;
            return db.SaveChanges();
        });
        Assert.DoesNotContain("Comentario agresivo.", await app.Client().GetStringAsync($"/reviews/{reviewId}"));
        Assert.Equal(1, app.WithDb(db => db.ReviewComments.IgnoreQueryFilters().Count()));
    }

    [Fact]
    public async Task Review_oculta_no_tiene_pagina()
    {
        using var app = new LabFactory();
        var ana = app.Client();
        await ana.RegisterAsync("ana");
        await ana.PostFormAsync(Matrix + "/review", Matrix + "/review", Review(9, "Una obra maestra del cine."));
        var reviewId = app.WithDb(db =>
        {
            var r = db.Reviews.Single();
            r.IsHidden = true;
            db.SaveChanges();
            return r.Id;
        });
        Assert.Equal(HttpStatusCode.NotFound, (await app.Client().GetAsync($"/reviews/{reviewId}")).StatusCode);
    }
}
