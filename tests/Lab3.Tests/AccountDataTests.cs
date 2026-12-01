using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using Lab3.Tests.Infrastructure;
using Lab3.Web.Controllers;
using Lab3.Web.Data;
using Lab3.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace Lab3.Tests;

/// <summary>Fase 16: avatar, importar de IMDb, exportar, estadísticas y borrar cuenta.</summary>
public class AccountDataTests
{
    private const string Matrix = "/titulo/pelicula/603";

    // PNG de 1×1 válido.
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    private static async Task<HttpResponseMessage> UploadAsync(HttpClient c, string url, string field, byte[] bytes, string fileName, string contentType)
    {
        var token = await c.GetTokenAsync("/cuenta/perfil");
        var form = new MultipartFormDataContent
        {
            { new StringContent(token), "__RequestVerificationToken" },
        };
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(file, field, fileName);
        return await c.PostAsync(url, form);
    }

    [Theory]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0, 0, 0, 0, 0, 0, 0 }, "jpg")]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0 }, "png")]
    [InlineData(new byte[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F', 0, 0, 0, 0, (byte)'W', (byte)'E', (byte)'B', (byte)'P' }, "webp")]
    [InlineData(new byte[] { (byte)'<', (byte)'s', (byte)'v', (byte)'g', 0, 0, 0, 0, 0, 0, 0, 0 }, null)]
    public void Detecta_el_tipo_real_de_imagen(byte[] header, string? expected) => Assert.Equal(expected, Avatars.Detect(header));

    [Fact]
    public async Task Subir_servir_y_reemplazar_avatar()
    {
        using var app = new LabFactory();
        var a = app.Client();
        await a.RegisterAsync("ana");

        var res = await UploadAsync(a, "/cuenta/avatar", "archivo", Png, "yo.png", "image/png");
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        var first = app.WithDb(db => db.Users.Single().AvatarUrl);
        Assert.NotNull(first);

        var img = await app.Client().GetAsync($"/avatar/{first}");
        Assert.Equal("image/png", img.Content.Headers.ContentType!.MediaType);
        Assert.Contains($"/avatar/{first}", await app.Client().GetStringAsync("/usuario/ana"));

        // Un "PNG" que en realidad es texto: rechazado.
        await UploadAsync(a, "/cuenta/avatar", "archivo", "<script>alert(1)</script>"u8.ToArray(), "x.png", "image/png");
        Assert.Equal(first, app.WithDb(db => db.Users.Single().AvatarUrl));

        // Reemplazar borra el archivo viejo.
        await UploadAsync(a, "/cuenta/avatar", "archivo", Png, "otra.png", "image/png");
        Assert.NotEqual(first, app.WithDb(db => db.Users.Single().AvatarUrl));
        Assert.Equal(HttpStatusCode.NotFound, (await app.Client().GetAsync($"/avatar/{first}")).StatusCode);

        // Nombres raros: 404 (sin path traversal).
        Assert.Equal(HttpStatusCode.NotFound, (await app.Client().GetAsync("/avatar/..%2F..%2Fappsettings.json")).StatusCode);
    }

    [Fact]
    public void Parser_del_CSV_de_IMDb()
    {
        const string csv = "﻿Const,Your Rating,Date Rated,Title,Title Type\n" +
                           "tt0133093,9,2024-05-01,\"Matrix, The\",Movie\r\n" +
                           "tt0903747,10,2024-05-02,\"Breaking \"\"Bad\"\"\",TV Series\n" +
                           "nm0000206,8,2024-05-03,Persona,Movie\n" +
                           "tt0000001,11,2024-05-03,Fuera de rango,Movie\n";
        var rows = ImdbCsv.Read(csv)!;
        Assert.Equal(2, rows.Count);
        Assert.Equal(new ImdbRating("tt0133093", 9, "Movie", new DateOnly(2024, 5, 1)), rows[0]);
        Assert.Null(ImdbCsv.Read("a,b,c\n1,2,3"));
    }

    [Fact]
    public async Task Importar_de_IMDb_sin_pisar_lo_que_ya_puntue()
    {
        using var app = new LabFactory();
        var a = app.Client();
        await a.RegisterAsync("ana");
        // Ya puntuó Matrix en Lab3 con 6: el 9 de IMDb no lo pisa.
        await a.PostFormAsync(Matrix + "/review", Matrix + "/review", new() { ["Rating"] = "6", ["Body"] = "", ["HasSpoilers"] = "false" });

        const string csv = "Const,Your Rating,Date Rated,Title Type\n" +
                           "tt0133093,9,2024-05-01,Movie\n" +
                           "tt0903747,10,2024-05-02,TV Series\n" +
                           "tt9999999,7,2024-05-03,Movie\n" +
                           "tt0959621,10,2024-05-04,TV Episode\n";
        var res = await UploadAsync(a, "/cuenta/importar", "archivo", System.Text.Encoding.UTF8.GetBytes(csv), "ratings.csv", "text/csv");
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);

        // En producción lo procesa el worker en segundo plano; acá, a mano.
        var jobId = app.WithDb(db => db.ImportJobs.Single().Id);
        Assert.Equal(ImportStatus.Pendiente, app.WithDb(db => db.ImportJobs.Single().Status));
        var worker = Microsoft.Extensions.DependencyInjection.ActivatorUtilities.CreateInstance<ImdbImportWorker>(app.Services);
        await worker.ProcessAsync(jobId, CancellationToken.None);
        var job = app.WithDb(db => db.ImportJobs.AsNoTracking().Single());
        Assert.Equal(ImportStatus.Terminado, job.Status);
        Assert.Equal(4, job.Processed);
        Assert.Equal(1, job.Imported);   // Breaking Bad
        Assert.Equal(3, job.Skipped);    // Matrix (ya estaba), no encontrado, episodio
        Assert.Null(job.Csv);            // no se guarda el archivo

        Assert.Equal(6, app.WithDb(db => db.Reviews.Single(r => r.Title.TmdbId == 603).Rating));
        Assert.Equal(10, app.WithDb(db => db.Reviews.Single(r => r.Title.TmdbId == 1396).Rating));
        Assert.Contains("Terminado", await a.GetStringAsync("/cuenta/importar"));

        // Un archivo que no es de IMDb.
        await UploadAsync(a, "/cuenta/importar", "archivo", "hola,chau\n1,2"u8.ToArray(), "x.csv", "text/csv");
        Assert.Equal(1, app.WithDb(db => db.ImportJobs.Count()));
    }

    [Fact]
    public async Task Exportar_mis_datos_en_zip()
    {
        using var app = new LabFactory();
        var a = app.Client();
        await a.RegisterAsync("ana");
        await a.PostFormAsync(Matrix + "/review", Matrix + "/review", new() { ["Rating"] = "9", ["Body"] = "=HYPERLINK(\"malo\"), con comas", ["HasSpoilers"] = "false" });

        var res = await a.GetAsync("/cuenta/exportar");
        Assert.Equal("application/zip", res.Content.Headers.ContentType!.MediaType);
        using var zip = new ZipArchive(await res.Content.ReadAsStreamAsync());
        Assert.Equal(["puntajes_y_reviews.csv", "watchlist.csv", "listas.csv", "diario.csv", "favoritos_titulos.csv", "favoritos_actores.csv"], zip.Entries.Select(e => e.Name));
        using var reader = new StreamReader(zip.GetEntry("puntajes_y_reviews.csv")!.Open());
        var text = await reader.ReadToEndAsync();
        Assert.Contains("pelicula,603,tt0133093,Matrix,,,9,", text);
        Assert.Contains("\"'=HYPERLINK(\"\"malo\"\"), con comas\"", text); // sin inyección de fórmulas

        Assert.Equal("'+1", AccountDataController.Csv("+1"));
    }

    [Fact]
    public async Task Estadisticas()
    {
        using var app = new LabFactory();
        var a = app.Client();
        await a.RegisterAsync("ana");
        await a.PostFormAsync(Matrix + "/review", Matrix + "/review", new() { ["Rating"] = "9", ["Body"] = "Una obra maestra.", ["HasSpoilers"] = "false" });
        await a.PostFormAsync("/titulo/serie/1429/review", "/titulo/serie/1429/review", new() { ["Rating"] = "8", ["Body"] = "", ["HasSpoilers"] = "false" });

        var html = await app.Client().GetStringAsync("/usuario/ana/estadisticas");
        Assert.Contains("Películas vistas", html);
        Assert.Contains("Horas de películas", html);
        Assert.Contains(">2<", html);   // Matrix: 136 min ≈ 2 h
        Assert.Contains("8,5", html);   // promedio
        Assert.Contains("Acción", html); // géneros
        Assert.Contains("1990s", html);
    }

    [Fact]
    public async Task Borrar_cuenta_con_contrasena()
    {
        using var app = new LabFactory();
        var a = app.Client();
        await a.RegisterAsync("ana");
        await a.PostFormAsync(Matrix + "/review", Matrix + "/review", new() { ["Rating"] = "9", ["Body"] = "Una obra maestra.", ["HasSpoilers"] = "false" });

        var res = await a.PostFormAsync("/cuenta/borrar", "/cuenta/borrar", new() { ["Password"] = "incorrecta-123" });
        Assert.Contains("La contraseña no es correcta", await res.Content.ReadAsStringAsync());
        Assert.Equal(1, app.WithDb(db => db.Users.Count()));

        res = await a.PostFormAsync("/cuenta/borrar", "/cuenta/borrar", new() { ["Password"] = "clave-segura-123" });
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal(0, app.WithDb(db => db.Users.Count()));
        Assert.Equal(0, app.WithDb(db => db.Reviews.IgnoreQueryFilters().Count()));
    }
}
