using System.Net;
using System.Net.Sockets;

namespace Lab3.Web.Services;

/// <summary>No se pudo bajar la imagen (URL inválida, sitio interno, muy grande, no es imagen…). El mensaje se muestra tal cual.</summary>
public sealed class RemoteImageException(string message, Exception? inner = null) : Exception(message, inner);

public interface IRemoteImageFetcher
{
    /// <summary>Baja una imagen de una URL pública (http/https, puertos 80 y 443) con un tope de bytes.</summary>
    Task<byte[]> FetchAsync(string url, long maxBytes, CancellationToken ct = default);
}

/// <summary>
/// Descarga la imagen de una URL que pega el usuario (búsqueda de actor por foto, PLAN-3 fase 22).
/// Defensa contra SSRF: solo http/https a los puertos 80 y 443, y cada conexión (también las de los redirects)
/// valida en el momento de conectar que la IP sea pública. Así no se puede llegar a la base, a phpMyAdmin,
/// a la red de la casa ni a 127.0.0.1, ni con DNS que cambia de IP entre la validación y la conexión.
/// </summary>
public sealed class RemoteImageFetcher(HttpClient http, ILogger<RemoteImageFetcher> logger) : IRemoteImageFetcher
{
    public const string DownloadError = "No pudimos descargar la imagen de esa URL. Probá con otra o subila desde la PC.";

    /// <summary>Handler del HttpClient: valida la IP en el ConnectCallback y no usa proxy.</summary>
    public static SocketsHttpHandler CreateHandler() => new()
    {
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = 3,
        UseProxy = false,
        UseCookies = false,
        PooledConnectionLifetime = TimeSpan.FromMinutes(2),
        ConnectCallback = ConnectToPublicAddressAsync,
    };

    public async Task<byte[]> FetchAsync(string url, long maxBytes, CancellationToken ct = default)
    {
        var uri = Validate(url);

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.Accept.ParseAdd("image/jpeg, image/png, image/webp, image/*;q=0.8");
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode)
                throw new RemoteImageException(DownloadError);
            if (response.Content.Headers.ContentLength is { } length && length > maxBytes)
                throw new RemoteImageException("La imagen de esa URL pesa más de 4 MB.");

            // Se lee con tope aunque no venga Content-Length (o mienta).
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(chunk, ct)) > 0)
            {
                if (buffer.Length + read > maxBytes)
                    throw new RemoteImageException("La imagen de esa URL pesa más de 4 MB.");
                buffer.Write(chunk, 0, read);
            }
            return buffer.ToArray();
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            logger.LogInformation("No se pudo bajar la imagen de {Host}: {Message}", uri.Host, ex.Message);
            throw new RemoteImageException(DownloadError, ex);
        }
    }

    /// <summary>URL absoluta http/https, sin usuario y contraseña, a los puertos 80 o 443.</summary>
    public static Uri Validate(string url)
    {
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new RemoteImageException("La URL tiene que empezar con http:// o https://.");
        if (uri.UserInfo.Length > 0 || !uri.IsDefaultPort)
            throw new RemoteImageException(DownloadError);
        return uri;
    }

    private static async ValueTask<Stream> ConnectToPublicAddressAsync(SocketsHttpConnectionContext context, CancellationToken ct)
    {
        var endpoint = context.DnsEndPoint;
        if (endpoint.Port is not (80 or 443))
            throw new HttpRequestException("Puerto no permitido.");

        var addresses = IPAddress.TryParse(endpoint.Host, out var literal)
            ? [literal]
            : await Dns.GetHostAddressesAsync(endpoint.Host, ct);
        var allowed = addresses.Where(IsPublic).ToArray();
        if (allowed.Length == 0)
            throw new HttpRequestException("La dirección no es pública.");

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(allowed, endpoint.Port, ct);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>Solo IPs de internet: nada de loopback, redes privadas, link-local, CGNAT, multicast ni reservadas.</summary>
    public static bool IsPublic(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();

        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = ip.GetAddressBytes();
            return !(b[0] == 0                                   // 0.0.0.0/8
                     || b[0] == 10                               // 10/8
                     || b[0] == 127                              // loopback
                     || (b[0] == 100 && b[1] >= 64 && b[1] <= 127) // 100.64/10 (CGNAT, Tailscale)
                     || (b[0] == 169 && b[1] == 254)             // link-local / metadata
                     || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) // 172.16/12 (Docker)
                     || (b[0] == 192 && b[1] == 0 && b[2] is 0 or 2) // 192.0.0/24, 192.0.2/24
                     || (b[0] == 192 && b[1] == 168)             // 192.168/16 (la casa)
                     || (b[0] == 198 && b[1] is 18 or 19)        // 198.18/15
                     || (b[0] == 198 && b[1] == 51 && b[2] == 100)
                     || (b[0] == 203 && b[1] == 0 && b[2] == 113)
                     || b[0] >= 224);                            // multicast y reservadas
        }

        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.IPv6Any) || ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal
                || ip.IsIPv6Multicast || ip.IsIPv6Teredo || ip.IsIPv6UniqueLocal)
                return false;
            var b = ip.GetAddressBytes();
            if (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x0d && b[3] == 0xb8) return false; // 2001:db8::/32 (documentación)
            if (b[0] == 0x00 && b[1] == 0x64 && b[2] == 0xff && b[3] == 0x9b) return false; // 64:ff9b::/96 (NAT64)
            if (b[0] == 0x20 && b[1] == 0x02) return false;                                   // 2002::/16 (6to4)
            return (b[0] & 0xE0) == 0x20;                                                     // solo 2000::/3 (global unicast)
        }

        return false;
    }
}
