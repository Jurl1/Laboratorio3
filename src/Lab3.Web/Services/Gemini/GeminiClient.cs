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
    /// <summary>Se prueban en orden si el modelo no existe (404) o está saturado (503). Separados por coma.</summary>
    public string FallbackModels { get; set; } = "gemini-3.8-flash,gemini-3.6-flash";
    /// <summary>Espera antes de reintentar cuando Google responde 503 (modelo saturado).</summary>
    public double RetryDelaySeconds { get; set; } = 1.5;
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

/// <summary>Gemini no responde, sin cuota o mal configurado. No es culpa de la foto. Status: el HTTP de Google, si hubo respuesta.</summary>
public sealed class GeminiUnavailableException(string message, Exception? inner = null, int? status = null) : Exception(message, inner)
{
    public int? Status { get; } = status;
    /// <summary>500/503: saturado del lado de Google; conviene probar en un rato.</summary>
    public bool Overloaded => Status is 500 or 502 or 503 or 504;
}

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

        // El modelo configurado y, si Google lo dio de baja o lo renombró (404), los de respaldo.
        var models = new[] { _opt.Model }
            .Concat(_opt.FallbackModels.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Where(m => m.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        string? lastError = null;
        int? lastStatus = null;
        foreach (var model in models)
        {
            var (status, json) = await PostAsync(model, BuildBody(image, mimeType, withSchema: true), ct);

            // 500/503: el modelo está saturado del lado de Google ("try again later"). Un reintento corto.
            if (IsOverloaded(status))
            {
                logger.LogWarning("Gemini ({Model}) saturado ({Status}). Reintento en {Delay} s.", model, status, _opt.RetryDelaySeconds);
                if (_opt.RetryDelaySeconds > 0) await Task.Delay(TimeSpan.FromSeconds(_opt.RetryDelaySeconds), ct);
                (status, json) = await PostAsync(model, BuildBody(image, mimeType, withSchema: true), ct);
            }
            if (status is >= 200 and < 300) return Parse(json, logger);

            // 400 que no es de la key: puede que el modelo no acepte el esquema de respuesta. Se reintenta sin él.
            if (status == 400 && !IsKeyError(json))
            {
                logger.LogWarning("Gemini ({Model}) rechazó el pedido con esquema: {Error}. Reintento sin esquema.", model, Describe(status, json));
                (status, json) = await PostAsync(model, BuildBody(image, mimeType, withSchema: false), ct);
                if (status is >= 200 and < 300) return Parse(json, logger);
            }

            lastError = Describe(status, json);
            lastStatus = status;
            logger.LogWarning("Gemini ({Model}) respondió {Error}", model, lastError);
            // Modelo inexistente o saturado: se prueba el siguiente. Key mal, sin cuota u otro error: no tiene sentido.
            if (status != 404 && !IsOverloaded(status)) break;
        }

        throw new GeminiUnavailableException(lastError ?? "Gemini no respondió.", status: lastStatus);
    }

    private static bool IsOverloaded(int status) => status is 500 or 502 or 503 or 504;

    private async Task<(int Status, string Json)> PostAsync(string model, object body, CancellationToken ct)
    {
        // La key va en un header (no en la URL) para que no quede en ningún log.
        using var request = new HttpRequestMessage(HttpMethod.Post, $"models/{Uri.EscapeDataString(model)}:generateContent")
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("x-goog-api-key", _opt.ApiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        try
        {
            using var response = await http.SendAsync(request, ct);
            return ((int)response.StatusCode, await response.Content.ReadAsStringAsync(ct));
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            throw new GeminiUnavailableException("Gemini no responde (sin conexión o se pasó el tiempo de espera).", ex);
        }
    }

    private static object BuildBody(byte[] image, string mimeType, bool withSchema)
    {
        var contents = new[]
        {
            new
            {
                role = "user",
                parts = new object[]
                {
                    new { text = withSchema ? Prompt : Prompt + " " + JsonInstructions },
                    new { inlineData = new { mimeType, data = Convert.ToBase64String(image) } },
                },
            },
        };
        if (!withSchema)
            return new { contents, generationConfig = new { temperature = 0 } };

        return new
        {
            contents,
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
    }

    /// <summary>Sin esquema, el formato se pide en el texto.</summary>
    public const string JsonInstructions =
        "Respondé solo con JSON, sin texto alrededor, con este formato: {\"candidatos\":[{\"nombre\":\"...\",\"confianza\":0.0}]}";

    private static bool IsKeyError(string json) =>
        json.Contains("API_KEY_INVALID", StringComparison.Ordinal) || json.Contains("API key not valid", StringComparison.OrdinalIgnoreCase);

    /// <summary>"404 NOT_FOUND: models/x is not found…": lo que dice Google, para el log y para el admin. Nunca incluye la key.</summary>
    public static string Describe(int status, string json)
    {
        string? message = null, code = null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("error", out var error))
            {
                message = error.TryGetProperty("message", out var m) ? m.GetString() : null;
                code = error.TryGetProperty("status", out var s) ? s.GetString() : null;
            }
        }
        catch (JsonException) { }
        var text = $"{status}{(code is null ? "" : " " + code)}{(message is null ? "" : ": " + message)}";
        if (status == 429) text = "se terminó la cuota (" + text + ")";
        return text.Length > 300 ? text[..300] + "…" : text;
    }

    /// <summary>Sin esquema, algunos modelos devuelven el JSON entre ```json y ```.</summary>
    private static string StripFences(string text)
    {
        text = text.Trim();
        if (!text.StartsWith("```", StringComparison.Ordinal)) return text;
        var firstLine = text.IndexOf('\n');
        var end = text.LastIndexOf("```", StringComparison.Ordinal);
        return firstLine > 0 && end > firstLine ? text[(firstLine + 1)..end].Trim() : text.Trim('`');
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

            using var answer = JsonDocument.Parse(StripFences(text.ToString()));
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
