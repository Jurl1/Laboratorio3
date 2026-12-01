using System.Net;
using System.Text;
using Lab3.Web.Services.Gemini;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Lab3.Tests;

/// <summary>PLAN-3 fase 22: el cliente real de Gemini contra respuestas con el formato de generateContent (sin red).</summary>
public class GeminiClientTests
{
    private sealed class StubHandler(HttpStatusCode status, string json) : HttpMessageHandler
    {
        public HttpRequestMessage? Last { get; private set; }
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Last = request;
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }

    private static (GeminiClient Client, StubHandler Handler) Create(string json, HttpStatusCode status = HttpStatusCode.OK, string? key = "clave-de-prueba")
    {
        var handler = new StubHandler(status, json);
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://generativelanguage.googleapis.com/v1beta/") };
        var opt = Options.Create(new GeminiOptions { ApiKey = key, Model = "gemini-3.5-flash-lite", RetryDelaySeconds = 0 });
        return (new GeminiClient(http, opt, NullLogger<GeminiClient>.Instance), handler);
    }

    private static string Answer(string innerJson, string finish = "STOP") => $$"""
    {
      "candidates": [{
        "content": { "role": "model", "parts": [ { "text": {{System.Text.Json.JsonSerializer.Serialize(innerJson)}} } ] },
        "finishReason": "{{finish}}",
        "index": 0
      }],
      "usageMetadata": { "promptTokenCount": 300, "candidatesTokenCount": 30, "totalTokenCount": 330 },
      "modelVersion": "gemini-3.5-flash-lite"
    }
    """;

    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4];

    [Fact]
    public async Task Manda_la_foto_con_la_key_en_el_header_y_lee_los_candidatos()
    {
        var (client, handler) = Create(Answer("""{"candidatos":[{"nombre":"Laurence Fishburne","confianza":0.2},{"nombre":"Keanu Reeves","confianza":0.93},{"nombre":"keanu reeves","confianza":0.5}]}"""));

        var guess = await client.IdentifyActorAsync(Jpeg, "image/jpeg");

        // Ordenados por confianza y sin repetidos.
        Assert.Equal(["Keanu Reeves", "Laurence Fishburne"], guess.Candidates.Select(c => c.Name));
        Assert.Equal(0.93, guess.Candidates[0].Confidence);
        Assert.Null(guess.BlockReason);

        var req = handler.Last!;
        Assert.Equal(HttpMethod.Post, req.Method);
        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models/gemini-3.5-flash-lite:generateContent", req.RequestUri!.ToString());
        Assert.Equal("clave-de-prueba", req.Headers.GetValues("x-goog-api-key").Single());
        Assert.DoesNotContain("clave-de-prueba", req.RequestUri.ToString()); // nunca en la URL
        Assert.Contains("\"inlineData\":{\"mimeType\":\"image/jpeg\",\"data\":\"/9j/4AECAwQ=\"}", handler.LastBody);
        Assert.Contains("\"responseMimeType\":\"application/json\"", handler.LastBody);
        Assert.Contains("\"responseSchema\"", handler.LastBody);
        using var body = System.Text.Json.JsonDocument.Parse(handler.LastBody!);
        Assert.Equal(GeminiClient.Prompt, body.RootElement.GetProperty("contents")[0].GetProperty("parts")[0].GetProperty("text").GetString());
        Assert.Contains("Devolvé siempre tu mejor candidato", GeminiClient.Prompt);
    }

    [Theory]
    [InlineData("""{ "promptFeedback": { "blockReason": "SAFETY" } }""", "SAFETY")]
    [InlineData("""{ "candidates": [ { "finishReason": "PROHIBITED_CONTENT", "index": 0 } ] }""", "PROHIBITED_CONTENT")]
    [InlineData("""{ "candidates": [] }""", "sin respuesta")]
    [InlineData("""{ "candidates": [ { "content": { "parts": [ { "text": "no es JSON" } ] }, "finishReason": "STOP" } ] }""", "respuesta inválida")]
    [InlineData("esto no es una respuesta", "respuesta inválida")]
    public void Bloqueos_y_respuestas_raras_no_devuelven_candidatos(string json, string reason)
    {
        var guess = GeminiClient.Parse(json);
        Assert.Empty(guess.Candidates);
        Assert.Equal(reason, guess.BlockReason);
    }

    [Fact]
    public void Lista_vacia_ignora_nombres_vacios_y_partes_de_razonamiento()
    {
        Assert.Empty(GeminiClient.Parse(Answer("""{"candidatos":[]}""")).Candidates);
        Assert.Empty(GeminiClient.Parse(Answer("""{"candidatos":[{"nombre":"  ","confianza":0.9}]}""")).Candidates);

        const string withThought = """
        { "candidates": [ { "content": { "parts": [
            { "text": "Pienso que es...", "thought": true },
            { "text": "{\"candidatos\":[{\"nombre\":\"Keanu Reeves\",\"confianza\":1.7}]}" }
        ] }, "finishReason": "STOP" } ] }
        """;
        var guess = GeminiClient.Parse(withThought);
        Assert.Equal("Keanu Reeves", guess.Candidates.Single().Name);
        Assert.Equal(1, guess.Candidates.Single().Confidence); // se acota a 0..1
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task Errores_del_servicio_son_no_disponible(HttpStatusCode status)
    {
        var (client, _) = Create("""{ "error": { "code": 429, "message": "Resource exhausted" } }""", status);
        await Assert.ThrowsAsync<GeminiUnavailableException>(() => client.IdentifyActorAsync(Jpeg, "image/jpeg"));
    }

    [Fact]
    public async Task Sin_key_no_llama_a_Gemini()
    {
        var (client, handler) = Create(Answer("""{"candidatos":[]}"""), key: null);
        Assert.False(client.IsConfigured);
        await Assert.ThrowsAsync<GeminiUnavailableException>(() => client.IdentifyActorAsync(Jpeg, "image/jpeg"));
        Assert.Null(handler.Last);
    }
}
