using System.Net;
using System.Text;
using Lab3.Web.Services.Gemini;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Lab3.Tests;

/// <summary>PLAN-3 fase 22: Gemini con modelo dado de baja, sin soporte de esquema o con la key mal.</summary>
public class GeminiFallbackTests
{
    /// <summary>Responde en orden; guarda cada pedido (URL y cuerpo).</summary>
    private sealed class SequenceHandler(params (HttpStatusCode Status, string Json)[] responses) : HttpMessageHandler
    {
        private int _next;
        public List<(string Url, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add((request.RequestUri!.ToString(), request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct)));
            var (status, json) = responses[Math.Min(_next++, responses.Length - 1)];
            return new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }

    private static (GeminiClient, SequenceHandler) Create(params (HttpStatusCode, string)[] responses)
    {
        var handler = new SequenceHandler(responses);
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://generativelanguage.googleapis.com/v1beta/") };
        var opt = Options.Create(new GeminiOptions { ApiKey = "clave", Model = "modelo-viejo", FallbackModels = "modelo-nuevo, otro-modelo", RetryDelaySeconds = 0 });
        return (new GeminiClient(http, opt, NullLogger<GeminiClient>.Instance), handler);
    }

    private static string Ok(string text) =>
        $$"""{ "candidates": [ { "content": { "parts": [ { "text": {{System.Text.Json.JsonSerializer.Serialize(text)}} } ] }, "finishReason": "STOP" } ] }""";

    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2];

    [Fact]
    public async Task Si_el_modelo_no_existe_prueba_el_siguiente()
    {
        var (client, handler) = Create(
            (HttpStatusCode.NotFound, """{ "error": { "code": 404, "message": "models/modelo-viejo is not found for API version v1beta", "status": "NOT_FOUND" } }"""),
            (HttpStatusCode.OK, Ok("""{"candidatos":[{"nombre":"Keanu Reeves","confianza":0.9}]}""")));

        var guess = await client.IdentifyActorAsync(Jpeg, "image/jpeg");

        Assert.Equal("Keanu Reeves", guess.Candidates.Single().Name);
        Assert.Contains("models/modelo-viejo:generateContent", handler.Requests[0].Url);
        Assert.Contains("models/modelo-nuevo:generateContent", handler.Requests[1].Url);
    }

    [Fact]
    public async Task Si_rechaza_el_esquema_reintenta_sin_el()
    {
        var (client, handler) = Create(
            (HttpStatusCode.BadRequest, """{ "error": { "code": 400, "message": "Invalid JSON payload received. Unknown name \"responseSchema\"", "status": "INVALID_ARGUMENT" } }"""),
            (HttpStatusCode.OK, Ok("```json\n{\"candidatos\":[{\"nombre\":\"Keanu Reeves\",\"confianza\":0.8}]}\n```")));

        var guess = await client.IdentifyActorAsync(Jpeg, "image/jpeg");

        Assert.Equal("Keanu Reeves", guess.Candidates.Single().Name); // con ```json alrededor también
        Assert.Contains("responseSchema", handler.Requests[0].Body);
        Assert.DoesNotContain("responseSchema", handler.Requests[1].Body);
        Assert.Contains("modelo-viejo", handler.Requests[1].Url); // mismo modelo
    }

    [Fact]
    public async Task Con_la_key_mal_no_reintenta_y_dice_por_que()
    {
        var (client, handler) = Create(
            (HttpStatusCode.BadRequest, """{ "error": { "code": 400, "message": "API key not valid. Please pass a valid API key.", "status": "INVALID_ARGUMENT", "details": [ { "reason": "API_KEY_INVALID" } ] } }"""));

        var ex = await Assert.ThrowsAsync<GeminiUnavailableException>(() => client.IdentifyActorAsync(Jpeg, "image/jpeg"));

        Assert.Single(handler.Requests);
        Assert.Equal("400 INVALID_ARGUMENT: API key not valid. Please pass a valid API key.", ex.Message);
        Assert.DoesNotContain("clave", ex.Message);
    }

    [Fact]
    public async Task Sin_cuota_no_prueba_otros_modelos()
    {
        var (client, handler) = Create(
            (HttpStatusCode.TooManyRequests, """{ "error": { "code": 429, "message": "Resource has been exhausted (e.g. check quota).", "status": "RESOURCE_EXHAUSTED" } }"""));

        var ex = await Assert.ThrowsAsync<GeminiUnavailableException>(() => client.IdentifyActorAsync(Jpeg, "image/jpeg"));
        Assert.Single(handler.Requests);
        Assert.StartsWith("se terminó la cuota", ex.Message);
    }

    private const string Overloaded = """{ "error": { "code": 503, "message": "The model is overloaded. Please try again later.", "status": "UNAVAILABLE" } }""";

    [Fact]
    public async Task Si_esta_saturado_reintenta_el_mismo_modelo()
    {
        var (client, handler) = Create(
            (HttpStatusCode.ServiceUnavailable, Overloaded),
            (HttpStatusCode.OK, Ok("""{"candidatos":[{"nombre":"Keanu Reeves","confianza":0.9}]}""")));

        Assert.Equal("Keanu Reeves", (await client.IdentifyActorAsync(Jpeg, "image/jpeg")).Candidates.Single().Name);
        Assert.Equal(2, handler.Requests.Count);
        Assert.All(handler.Requests, r => Assert.Contains("modelo-viejo", r.Url));
    }

    [Fact]
    public async Task Si_sigue_saturado_prueba_otro_modelo()
    {
        var (client, handler) = Create(
            (HttpStatusCode.ServiceUnavailable, Overloaded),
            (HttpStatusCode.ServiceUnavailable, Overloaded),
            (HttpStatusCode.OK, Ok("""{"candidatos":[{"nombre":"Keanu Reeves","confianza":0.9}]}""")));

        Assert.Equal("Keanu Reeves", (await client.IdentifyActorAsync(Jpeg, "image/jpeg")).Candidates.Single().Name);
        Assert.Contains("modelo-nuevo", handler.Requests[2].Url);
    }

    [Fact]
    public async Task Si_todos_estan_saturados_lo_dice()
    {
        var (client, handler) = Create((HttpStatusCode.ServiceUnavailable, Overloaded));

        var ex = await Assert.ThrowsAsync<GeminiUnavailableException>(() => client.IdentifyActorAsync(Jpeg, "image/jpeg"));
        Assert.True(ex.Overloaded);
        Assert.Equal(6, handler.Requests.Count); // 3 modelos × (pedido + reintento)
        Assert.Equal("503 UNAVAILABLE: The model is overloaded. Please try again later.", ex.Message);
    }

    /// <summary>El primer modelo no contesta nunca (se queda pensando); el segundo sí.</summary>
    private sealed class SlowFirstHandler : HttpMessageHandler
    {
        public List<string> Urls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Urls.Add(request.RequestUri!.ToString());
            if (Urls.Count == 1) await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(Ok("""{"candidatos":[{"nombre":"Keanu Reeves","confianza":0.9}]}"""), Encoding.UTF8, "application/json"),
            };
        }
    }

    [Fact]
    public async Task Si_un_modelo_tarda_demasiado_prueba_otro()
    {
        var handler = new SlowFirstHandler();
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://generativelanguage.googleapis.com/v1beta/") };
        var opt = Options.Create(new GeminiOptions { ApiKey = "clave", Model = "lento", FallbackModels = "rapido", RequestTimeoutSeconds = 0.3, RetryDelaySeconds = 0 });
        var client = new GeminiClient(http, opt, NullLogger<GeminiClient>.Instance);

        var guess = await client.IdentifyActorAsync(Jpeg, "image/jpeg");

        Assert.Equal("Keanu Reeves", guess.Candidates.Single().Name);
        Assert.Contains("models/lento:", handler.Urls[0]);
        Assert.Contains("models/rapido:", handler.Urls[1]);
    }

    [Fact]
    public async Task Si_todos_tardan_demasiado_lo_dice()
    {
        var handler = new SlowFirstHandler();
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://generativelanguage.googleapis.com/v1beta/") };
        var opt = Options.Create(new GeminiOptions { ApiKey = "clave", Model = "lento", FallbackModels = "", RequestTimeoutSeconds = 0.3 });
        var client = new GeminiClient(http, opt, NullLogger<GeminiClient>.Instance);

        var ex = await Assert.ThrowsAsync<GeminiUnavailableException>(() => client.IdentifyActorAsync(Jpeg, "image/jpeg"));
        Assert.True(ex.Overloaded);
        Assert.StartsWith("504 TIMEOUT: lento tardó más de", ex.Message);
    }

    [Fact]
    public async Task Si_ningun_modelo_existe_avisa_el_ultimo_error()
    {
        var notFound = (HttpStatusCode.NotFound, """{ "error": { "code": 404, "message": "not found", "status": "NOT_FOUND" } }""");
        var (client, handler) = Create(notFound, notFound, notFound);

        var ex = await Assert.ThrowsAsync<GeminiUnavailableException>(() => client.IdentifyActorAsync(Jpeg, "image/jpeg"));
        Assert.Equal(3, handler.Requests.Count); // modelo-viejo, modelo-nuevo, otro-modelo
        Assert.Equal("404 NOT_FOUND: not found", ex.Message);
    }
}
