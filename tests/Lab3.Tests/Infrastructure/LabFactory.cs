using System.Net;
using System.Text.RegularExpressions;
using Lab3.Web.Data;
using Lab3.Web.Services.Tmdb;
using Lab3.Web.Services.YouTube;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Lab3.Tests.Infrastructure;

/// <summary>
/// Levanta la app completa en memoria con clientes falsos de TMDB y YouTube (sin red, sin API keys).
/// Base de datos: SQLite en memoria por defecto. Con la variable LAB3_TEST_MYSQL (connection string
/// sin "Database", ej. "Server=127.0.0.1;User=root;Password=root") usa un MySQL real: una base nueva
/// por test, creada con las migraciones de verdad. Así corre el CI.
/// </summary>
public sealed class LabFactory : WebApplicationFactory<Program>
{
    private static readonly string? MySqlServer = Environment.GetEnvironmentVariable("LAB3_TEST_MYSQL");
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly string? _mysqlConnection = MySqlServer is { Length: > 0 }
        ? $"{MySqlServer.TrimEnd(';')};Database=lab3_test_{Guid.NewGuid():N}"
        : null;

    public FakeTmdb Tmdb { get; } = new();
    /// <summary>Carpeta temporal para los avatares de este test (se borra al terminar).</summary>
    public string AvatarDir { get; } = Path.Combine(Path.GetTempPath(), "lab3-tests-" + Guid.NewGuid().ToString("N"));
    public FakeYouTube YouTube { get; } = new();
    public FakeGemini Gemini { get; } = new();
    public FakeRemoteImages RemoteImages { get; } = new();

    public LabFactory()
    {
        _connection.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", _mysqlConnection ?? "Server=no-se-usa");
        builder.UseSetting("RateLimit:AuthPerMinute", "1000");
        builder.UseSetting("RateLimit:SocialPerMinute", "1000");
        builder.UseSetting("RateLimit:PhotoPerMinute", "1000");
        builder.UseSetting("Avatars:Path", AvatarDir);
        Lab3.Web.Services.ImdbImportWorker.Delay = TimeSpan.Zero;

        builder.ConfigureServices(services =>
        {
            if (_mysqlConnection is null)
            {
                services.RemoveAll<DbContextOptions<AppDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
                services.AddDbContext<AppDbContext>(o => o.UseSqlite(_connection));
            }

            services.RemoveAll<ITmdbClient>();
            services.AddSingleton<ITmdbClient>(Tmdb);
            services.RemoveAll<IYouTubeClient>();
            services.AddSingleton<IYouTubeClient>(YouTube);
            services.RemoveAll<Lab3.Web.Services.Gemini.IGeminiClient>();
            services.AddSingleton<Lab3.Web.Services.Gemini.IGeminiClient>(Gemini);
            services.RemoveAll<Lab3.Web.Services.IRemoteImageFetcher>();
            services.AddSingleton<Lab3.Web.Services.IRemoteImageFetcher>(RemoteImages);

            // El worker de importación usa la misma conexión SQLite en paralelo (no es thread-safe):
            // en los tests se procesa a mano con ImdbImportWorker.ProcessAsync.
            foreach (var hosted in services.Where(d => d.ImplementationType == typeof(Lab3.Web.Services.ImdbImportWorker)
                                                       || d.ImplementationType == typeof(Lab3.Web.Services.CacheCleanup)
                                                       || d.ImplementationType == typeof(Lab3.Web.Services.FavoritesWatcher)).ToList())
                services.Remove(hosted);
        });
    }

    /// <summary>Cliente con cookies, sin seguir redirects, por HTTPS (las cookies son Secure).</summary>
    public HttpClient Client() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false,
        HandleCookies = true,
    });

    public T WithDb<T>(Func<AppDbContext, T> action)
    {
        using var scope = Services.CreateScope();
        return action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _mysqlConnection is not null)
        {
            try { WithDb(db => db.Database.EnsureDeleted()); } catch (InvalidOperationException) { /* la app nunca arrancó */ }
        }
        base.Dispose(disposing);
        if (disposing)
        {
            _connection.Dispose();
            if (Directory.Exists(AvatarDir)) Directory.Delete(AvatarDir, recursive: true);
        }
    }
}

public static partial class HttpExtensions
{
    /// <summary>Lee el anti-forgery token del formulario o del meta tag de la página.</summary>
    public static async Task<string> GetTokenAsync(this HttpClient client, string url)
    {
        var html = await client.GetStringAsync(url);
        var m = TokenInput().Match(html);
        if (m.Success) return WebUtility.HtmlDecode(m.Groups[1].Value);
        m = TokenMeta().Match(html);
        if (m.Success) return WebUtility.HtmlDecode(m.Groups[1].Value);
        throw new InvalidOperationException($"No hay anti-forgery token en {url}");
    }

    public static async Task<HttpResponseMessage> PostFormAsync(this HttpClient client, string pageUrl, string postUrl, Dictionary<string, string> fields)
    {
        var token = await client.GetTokenAsync(pageUrl);
        var data = new Dictionary<string, string>(fields) { ["__RequestVerificationToken"] = token };
        return await client.PostAsync(postUrl, new FormUrlEncodedContent(data));
    }

    public static async Task RegisterAsync(this HttpClient client, string user, string password = "clave-segura-123")
    {
        var res = await client.PostFormAsync("/cuenta/registro", "/cuenta/registro", new()
        {
            ["UserName"] = user,
            ["DisplayName"] = $"Nombre {user}",
            ["Email"] = $"{user}@test.local",
            ["Password"] = password,
            ["ConfirmPassword"] = password,
        });
        if (res.StatusCode != HttpStatusCode.Redirect)
            throw new InvalidOperationException($"Registro falló: {(int)res.StatusCode}\n{await res.Content.ReadAsStringAsync()}");
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex TokenInput();

    [GeneratedRegex("<meta name=\"request-verification-token\" content=\"([^\"]+)\"")]
    private static partial Regex TokenMeta();
}
