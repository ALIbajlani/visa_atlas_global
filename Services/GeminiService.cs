using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace VisaAtlas.Services;

/// <summary>
/// Free, key-less LLM client backed by Pollinations.ai's OpenAI-compatible
/// endpoint (text.pollinations.ai/openai). No signup, no API key, free for
/// personal use. Subject to their fair-use rate limits.
///
/// The class name stays GeminiService for compatibility with existing
/// references throughout the app — the underlying provider has changed.
/// </summary>
public class GeminiService
{
    // Pollinations free model identifiers — verify the live list at
    // https://pollinations.ai/ if a model rejects requests.
    private const string DefaultModel = "openai";
    private const string Endpoint = "https://text.pollinations.ai/openai";
    private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(45) };

    public string Model => string.IsNullOrWhiteSpace(AppSettings.Get("AssistantModel"))
        ? DefaultModel
        : AppSettings.Get("AssistantModel")!;

    public string Provider => "Pollinations.ai (free, no key)";

    /// <summary>Always true — the provider is free and key-less.</summary>
    public bool IsConfigured => true;

    public record Message(string Role, string Text);

    /// <summary>
    /// Send the system prompt + chat history to the configured model and
    /// return the text reply. Throws with a useful error on HTTP / parse failure.
    /// </summary>
    public async Task<string> AskAsync(
        string systemPrompt,
        IList<Message> history,
        CancellationToken ct = default)
    {
        var body = BuildRequestJson(Model, systemPrompt, history);

        using var req = new HttpRequestMessage(HttpMethod.Post, Endpoint)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        req.Headers.Accept.Add(new System.Net.Http.Headers.MediaTypeWithQualityHeaderValue("application/json"));

        using var resp = await _http.SendAsync(req, ct);
        var raw = await resp.Content.ReadAsStringAsync(ct);

        if (!resp.IsSuccessStatusCode)
        {
            var detail = TryExtractErrorMessage(raw) ?? raw;
            // Truncate to keep the InfoBar readable
            if (detail.Length > 400) detail = detail.Substring(0, 400) + "…";
            throw new HttpRequestException(
                $"Assistant error {(int)resp.StatusCode}: {detail}");
        }
        return ExtractTextFromResponse(raw);
    }

    // ---- Request building (manual JSON, trim-safe) ----

    private static string BuildRequestJson(string model, string systemPrompt, IList<Message> history)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteString("model", model);

            w.WritePropertyName("messages");
            w.WriteStartArray();

            // System prompt as the first message — OpenAI format.
            if (!string.IsNullOrWhiteSpace(systemPrompt))
            {
                w.WriteStartObject();
                w.WriteString("role", "system");
                w.WriteString("content", systemPrompt);
                w.WriteEndObject();
            }
            // Chat history — Pollinations expects "user" / "assistant" roles.
            foreach (var m in history)
            {
                w.WriteStartObject();
                w.WriteString("role", NormalizeRole(m.Role));
                w.WriteString("content", m.Text);
                w.WriteEndObject();
            }

            w.WriteEndArray();

            // Pollinations-specific: keep the request out of the public feed.
            w.WriteBoolean("private", true);
            w.WriteNumber("temperature", 0.4);

            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private static string NormalizeRole(string role) => role switch
    {
        "user" => "user",
        "assistant" => "assistant",
        "model" => "assistant",          // legacy Gemini-style role
        _ => "user"
    };

    // ---- Response parsing (OpenAI-compatible Chat Completions shape) ----

    private static string ExtractTextFromResponse(string raw)
    {
        try
        {
            using var doc = JsonDocument.Parse(raw);
            // Standard OpenAI shape: choices[0].message.content
            if (doc.RootElement.TryGetProperty("choices", out var choices) &&
                choices.GetArrayLength() > 0)
            {
                var first = choices[0];
                if (first.TryGetProperty("message", out var msg) &&
                    msg.TryGetProperty("content", out var content))
                {
                    var text = content.GetString();
                    if (!string.IsNullOrWhiteSpace(text)) return text!.Trim();
                }
                // Some Pollinations models reply with .text instead of .message.content
                if (first.TryGetProperty("text", out var t))
                {
                    var text = t.GetString();
                    if (!string.IsNullOrWhiteSpace(text)) return text!.Trim();
                }
            }
            // Fallback: some models return a top-level string
            if (doc.RootElement.ValueKind == JsonValueKind.String)
                return doc.RootElement.GetString()?.Trim() ?? "(empty response)";

            return "(no text in response)";
        }
        catch
        {
            // Some Pollinations endpoints return plain text rather than JSON.
            return string.IsNullOrWhiteSpace(raw) ? "(empty response)" : raw.Trim();
        }
    }

    private static string? TryExtractErrorMessage(string raw)
    {
        try
        {
            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.TryGetProperty("error", out var err))
            {
                if (err.ValueKind == JsonValueKind.String) return err.GetString();
                if (err.TryGetProperty("message", out var msg)) return msg.GetString();
            }
        }
        catch { }
        return null;
    }
}
