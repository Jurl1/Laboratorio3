using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Lab3.Web.Services.Gemini;

/// <summary>
/// Búsqueda de actor por foto (PLAN-3 fase 22). Gemini solo sugiere nombres: todo lo que se muestra
/// (foto, filmografía) sale de TMDB. La key vive solo en el servidor.
/// </summary>
public sealed class GeminiOptions
{
    /// <summary>API key de Google AI Studio. Variable de entorno: Gemini__ApiKey.</summary>
    public string? ApiKey { get; set; }
    /// <summary>Modelo Flash con visión. Confirmar el vigente en la documentación de Google: cambian seguido.</summary>
    public string Model { get; set; } = "gemini-3.5-flash-lite";
    /// <summary>Búsquedas por usuario en 24 h.</summary>
    public int DailyPerUser { get; set; } = 20;
    /// <summary>Búsquedas de todo el sitio en 24 h (cuida la cuota gratuita).</summary>
    public int DailyTotal { get; set; } = 200;
}

public sealed record ActorCandidate(string Name, double Confidence);

/// <summary>Candidatos ordenados por confianza. Lista vacía: Gemini no reconoció a nadie (o bloqueó la respuesta).</summary>
public sealed record ActorGuess(List<ActorCandidate> Candidates, string? BlockReason = null);

public interface IGeminiClient
{
    bool IsConfigured { get; }
    Task<ActorGuess> IdentifyActorAsync(byte[] image, string mimeType, CancellationToken ct = default);
}

/// <summary>Gemini no responde, sin cuota o mal configurado. No es culpa de la foto.</summary>
public sealed class GeminiUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

public sealed class GeminiClient(HttpClient http, IOptions<GeminiOptions> options, ILogger<GeminiClient> logger) : IGeminiClient
{
    public const int MaxCandidates = 3;

    /// <summary>
    /// Prompt fijo, sin texto del usuario. Siempre se pide el mejor candidato (aunque la confianza sea baja);
    /// la lista vacía queda solo para fotos sin personas.
    /// </summary>
    public const string Prompt =
        "La foto muestra a un actor o actriz de cine o televisión. Devolvé siempre tu mejor candidato, y hasta 2 alternativas, " +
        "con su nombre completo tal como figura en los créditos y una confianza entre 0 y 1, aunque la confianza sea baja. " +
        "Usá también el contexto de la imagen: escena, vestuario, póster o texto visible. " +
        "Devolvé la lista vacía solo si en la foto no hay ninguna persona. No describas a la persona.";

    private readonly GeminiOptions _opt = options.Value;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_opt.ApiKey);

    public async Task<ActorGuess> IdentifyActorAsync(byte[] image, string mimeType, CancellationToken ct = default)
    {
        if (!IsConfigured) throw new GeminiUnavailableException("Falta configurar Gemini__ApiKey.");

        var body = new
        {
            contents = new[]
            {
                new
                {
                    role = "user",
                    parts = new object[]
                    {
                        new { text = Prompt },
                        new { inlineData = new { mimeType, data = Convert.ToBase64String(image) } },
                    },
                },
            },
            generationConfig = new
            {
                temperature = 0,
                responseMimeType = "application/json",
                responseSchema = new
                {
                    type = "OBJECT",
                    properties = new
                    {
                        candidatos = new
                        {
                            type = "ARRAY",
                            items = new
                            {
                                type = "OBJECT",
                                properties = new
                                {
                                    nombre = new { type = "STRING" },
                                    confianza = new { type = "NUMBER" },
                                },
                                required = new[] { "nombre", "confianza" },
                            },
                        },
                    },
                    required = new[] { "candidatos" },
                },
            },
        };

        // La key va en un header (no en la URL) para que no quede en ningún log.
        using var request = new HttpRequestMessage(HttpMethod.Post, $"models/{Uri.EscapeDataString(_opt.Model)}:generateContent")
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("x-goog-api-key", _opt.ApiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            throw new GeminiUnavailableException("Gemini no responde.", ex);
        }

        using (response)
        {
            var json = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
            {
                // 429: sin cuota. 5xx: caído. 400/403: key o modelo mal configurados. En ningún caso es culpa de la foto.
                logger.LogWarning("Gemini respondió {Status}: {Body}", (int)response.StatusCode, json.Length > 500 ? json[..500] : json);
                throw new GeminiUnavailableException(response.StatusCode == HttpStatusCode.TooManyRequests
                    ? "Gemini: se terminó la cuota."
                    : $"Gemini respondió {(int)response.StatusCode}.");
            }
            return Parse(json, logger);
        }
    }

    /// <summary>Lee la respuesta de generateContent. Público para los tests.</summary>
    public static ActorGuess Parse(string json, ILogger? logger = null)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (root.TryGetProperty("promptFeedback", out var feedback) && feedback.TryGetProperty("blockReason", out var block))
                return new ActorGuess([], block.GetString());

            if (!root.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0)
                return new ActorGuess([], "sin respuesta");

            var first = candidates[0];
            var finish = first.TryGetProperty("finishReason", out var f) ? f.GetString() : null;
            if (finish is not null and not "STOP" and not "MAX_TOKENS")
                return new ActorGuess([], finish); // SAFETY, PROHIBITED_CONTENT, IMAGE_SAFETY…

            var text = new StringBuilder();
            if (first.TryGetProperty("content", out var content) && content.TryGetProperty("parts", out var parts))
            {
                foreach (var part in parts.EnumerateArray())
                {
                    if (part.TryGetProperty("thought", out var thought) && thought.ValueKind == JsonValueKind.True) continue;
                    if (part.TryGetProperty("text", out var t)) text.Append(t.GetString());
                }
            }

            using var answer = JsonDocument.Parse(text.ToString());
            if (!answer.RootElement.TryGetProperty("candidatos", out var list) || list.ValueKind != JsonValueKind.Array)
                return new ActorGuess([], "respuesta inválida");

            var result = new List<ActorCandidate>();
            foreach (var item in list.EnumerateArray())
            {
                var name = item.TryGetProperty("nombre", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString()?.Trim() : null;
                if (string.IsNullOrWhiteSpace(name) || name.Length > 100) continue;
                var confidence = item.TryGetProperty("confianza", out var c) && c.TryGetDouble(out var d) ? Math.Clamp(d, 0, 1) : 0;
                if (result.Any(r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) continue;
                result.Add(new ActorCandidate(name, confidence));
            }
            return new ActorGuess(result.OrderByDescending(r => r.Confidence).Take(MaxCandidates).ToList());
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            logger?.LogWarning(ex, "Respuesta de Gemini inválida");
            return new ActorGuess([], "respuesta inválida");
        }
    }
}
