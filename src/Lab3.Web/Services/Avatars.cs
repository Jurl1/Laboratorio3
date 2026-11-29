using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Lab3.Web.Services;

public sealed class AvatarOptions
{
    /// <summary>Carpeta donde se guardan (en Docker: volumen /data/avatars). Variable: Avatars__Path.</summary>
    public string Path { get; set; } = "App_Data/avatars";
}

/// <summary>
/// Avatares subidos por los usuarios (PLAN-2 fase 16). Se sirven desde el propio sitio (la CSP no cambia).
/// Se valida el contenido real del archivo (magic bytes), no la extensión que manda el navegador.
/// </summary>
public sealed partial class Avatars(Microsoft.Extensions.Options.IOptions<AvatarOptions> options, IWebHostEnvironment env)
{
    public const long MaxBytes = 2 * 1024 * 1024;

    private readonly string _dir = System.IO.Path.IsPathRooted(options.Value.Path)
        ? options.Value.Path
        : System.IO.Path.Combine(env.ContentRootPath, options.Value.Path);

    /// <summary>Guarda la imagen y devuelve el nombre del archivo. Null si no es JPG, PNG o WebP válido.</summary>
    public async Task<string?> SaveAsync(string userId, IFormFile file, CancellationToken ct)
    {
        if (file.Length is 0 or > MaxBytes) return null;

        var header = new byte[12];
        await using (var peek = file.OpenReadStream())
        {
            var read = await peek.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, ct);
            if (read < header.Length) return null;
        }
        var ext = Detect(header);
        if (ext is null) return null;

        Directory.CreateDirectory(_dir);
        // Nombre aleatorio: no se adivina y cambia en cada subida (el navegador no muestra el viejo cacheado).
        var name = $"{SafeId(userId)}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant()}.{ext}";
        await using var output = File.Create(System.IO.Path.Combine(_dir, name));
        await using var input = file.OpenReadStream();
        await input.CopyToAsync(output, ct);
        return name;
    }

    public void Delete(string? name)
    {
        if (name is null || !ValidName().IsMatch(name)) return;
        var path = System.IO.Path.Combine(_dir, name);
        if (File.Exists(path)) File.Delete(path);
    }

    /// <summary>Ruta física del avatar, o null si el nombre es inválido o no existe.</summary>
    public string? PathOf(string name)
    {
        if (!ValidName().IsMatch(name)) return null;
        var path = System.IO.Path.Combine(_dir, name);
        return File.Exists(path) ? path : null;
    }

    public static string ContentType(string name) => System.IO.Path.GetExtension(name) switch
    {
        ".png" => "image/png",
        ".webp" => "image/webp",
        _ => "image/jpeg",
    };

    /// <summary>JPG (FF D8 FF), PNG (89 50 4E 47 0D 0A 1A 0A) o WebP (RIFF....WEBP).</summary>
    public static string? Detect(ReadOnlySpan<byte> h)
    {
        if (h.Length >= 3 && h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF) return "jpg";
        if (h.Length >= 8 && h[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return "png";
        if (h.Length >= 12 && h[..4].SequenceEqual("RIFF"u8) && h[8..12].SequenceEqual("WEBP"u8)) return "webp";
        return null;
    }

    private static string SafeId(string id) => new(id.Where(char.IsAsciiLetterOrDigit).Take(36).ToArray());

    [GeneratedRegex("^[a-zA-Z0-9]{1,36}-[a-f0-9]{12}\\.(jpg|png|webp)$")]
    private static partial Regex ValidName();
}
