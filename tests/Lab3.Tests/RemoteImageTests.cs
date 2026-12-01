using System.Net;
using Lab3.Web.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace Lab3.Tests;

/// <summary>PLAN-3 fase 22: la descarga de imágenes por URL no puede usarse para entrar a la red interna (SSRF).</summary>
public class RemoteImageTests
{
    [Theory]
    [InlineData("8.8.8.8", true)]
    [InlineData("104.21.19.192", true)]
    [InlineData("2606:4700::6810:13c0", true)]
    [InlineData("127.0.0.1", false)]          // loopback
    [InlineData("10.1.2.3", false)]           // privada
    [InlineData("172.18.0.5", false)]         // red de Docker (la base, phpMyAdmin)
    [InlineData("192.168.0.151", false)]      // el LXC en la casa
    [InlineData("100.100.100.100", false)]    // CGNAT / Tailscale
    [InlineData("169.254.169.254", false)]    // metadata de la nube
    [InlineData("0.0.0.0", false)]
    [InlineData("224.0.0.1", false)]          // multicast
    [InlineData("::1", false)]
    [InlineData("::ffff:192.168.0.1", false)] // IPv4 privada disfrazada de IPv6
    [InlineData("fe80::1", false)]
    [InlineData("fd00::1", false)]
    [InlineData("64:ff9b::c0a8:1", false)]    // NAT64
    public void Solo_se_permiten_IPs_publicas(string ip, bool expected) =>
        Assert.Equal(expected, RemoteImageFetcher.IsPublic(IPAddress.Parse(ip)));

    [Theory]
    [InlineData("file:///etc/passwd")]
    [InlineData("ftp://example.com/a.jpg")]
    [InlineData("http://example.com:8080/a.jpg")]
    [InlineData("http://usuario:clave@example.com/a.jpg")]
    [InlineData("/relativa.jpg")]
    public void Urls_no_permitidas(string url) =>
        Assert.Throws<RemoteImageException>(() => RemoteImageFetcher.Validate(url));

    [Theory]
    [InlineData("http://127.0.0.1/a.jpg")]
    [InlineData("http://localhost/a.jpg")]
    [InlineData("http://169.254.169.254/latest/meta-data/")]
    [InlineData("http://192.168.0.151/a.jpg")]
    public async Task El_cliente_real_no_se_conecta_a_direcciones_internas(string url)
    {
        using var http = new HttpClient(RemoteImageFetcher.CreateHandler()) { Timeout = TimeSpan.FromSeconds(5) };
        var fetcher = new RemoteImageFetcher(http, NullLogger<RemoteImageFetcher>.Instance);
        var ex = await Assert.ThrowsAsync<RemoteImageException>(() => fetcher.FetchAsync(url, 1024));
        Assert.Equal(RemoteImageFetcher.DownloadError, ex.Message);
    }
}
