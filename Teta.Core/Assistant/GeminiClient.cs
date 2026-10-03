using System.Net;
using System.Text;
using System.Text.Json;

namespace Teta.Assistant;

/// <summary>One turn of the conversation, as the model sees it.</summary>
public sealed record ChatTurn(bool IsUser, string Text);

/// <summary>The text the model answered with, or what went wrong (already in words for the person).</summary>
public sealed record GeminiResult(string? Text, string? Error)
{
    public bool Ok => Error is null;
}

/// <summary>
/// Talks to Gemini's generateContent. The model is asked for JSON in a fixed shape, so the answer
/// can be read by <see cref="AssistantParser"/>. Nothing here throws for a network or server problem.
/// </summary>
public sealed class GeminiClient
{
    public const string DefaultModel = "gemini-2.5-flash-lite";
    public const string DefaultBaseUrl = "https://generativelanguage.googleapis.com/v1beta";

    private readonly HttpClient _http;
    private readonly string _key;
    private readonly string _url;

    public GeminiClient(HttpClient http, string apiKey, string? baseUrl = null, string? model = null)
    {
        _http = http;
        _key = apiKey;
        _url = $"{(string.IsNullOrWhiteSpace(baseUrl) ? DefaultBaseUrl : baseUrl).TrimEnd('/')}/models/{(string.IsNullOrWhiteSpace(model) ? DefaultModel : model)}:generateContent";
    }

    public async Task<GeminiResult> GenerateAsync(string systemPrompt, IReadOnlyList<ChatTurn> history, string userMessage, CancellationToken cancel = default)
    {
        if (string.IsNullOrWhiteSpace(_key))
            return new(null, "Falta a chave da API do Gemini.");
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, _url)
            {
                Content = new StringContent(BuildRequest(systemPrompt, history, userMessage), Encoding.UTF8, "application/json"),
            };
            request.Headers.Add("x-goog-api-key", _key);
            using var response = await _http.SendAsync(request, cancel).ConfigureAwait(false);
            return ReadResponse(response.StatusCode, await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            return new(null, "O Gemini demorou demasiado a responder. Tenta outra vez.");
        }
        catch (HttpRequestException)
        {
            return new(null, "Sem ligação ao Gemini. Verifica a rede e tenta outra vez.");
        }
    }

    /// <summary>The request body: the instructions, the conversation, and the shape the answer must have.</summary>
    public static string BuildRequest(string systemPrompt, IReadOnlyList<ChatTurn> history, string userMessage)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            json.WriteStartObject("systemInstruction");
            WriteParts(json, systemPrompt);
            json.WriteEndObject();

            json.WriteStartArray("contents");
            foreach (var turn in history)
                WriteContent(json, turn.IsUser ? "user" : "model", turn.Text);
            WriteContent(json, "user", userMessage);
            json.WriteEndArray();

            json.WriteStartObject("generationConfig");
            json.WriteNumber("temperature", 0.3);
            json.WriteString("responseMimeType", "application/json");
            json.WritePropertyName("responseSchema");
            WriteSchema(json);
            json.WriteEndObject();
            json.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Turns the HTTP answer into the model's text, or into an explanation in Portuguese.</summary>
    public static GeminiResult ReadResponse(HttpStatusCode status, string body)
    {
        if (status != HttpStatusCode.OK)
            return new(null, Explain(status, body));
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.TryGetProperty("promptFeedback", out var feedback) && feedback.TryGetProperty("blockReason", out _))
                return new(null, "O Gemini não respondeu a este pedido (conteúdo bloqueado). Tenta dizê-lo de outra forma.");
            if (root.TryGetProperty("candidates", out var candidates) && candidates.ValueKind == JsonValueKind.Array && candidates.GetArrayLength() > 0 &&
                candidates[0].TryGetProperty("content", out var content) && content.TryGetProperty("parts", out var parts) && parts.ValueKind == JsonValueKind.Array)
            {
                var text = string.Concat(parts.EnumerateArray().Select(p => p.TryGetProperty("text", out var t) ? t.GetString() : ""));
                if (!string.IsNullOrWhiteSpace(text))
                    return new(text, null);
            }
            return new(null, "O Gemini devolveu uma resposta vazia. Tenta outra vez.");
        }
        catch (JsonException)
        {
            return new(null, "O Gemini devolveu uma resposta que não consegui ler.");
        }
    }

    private static string Explain(HttpStatusCode status, string body)
    {
        var message = "";
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var error) && error.TryGetProperty("message", out var m))
                message = m.GetString() ?? "";
        }
        catch (JsonException)
        {
        }
        return status switch
        {
            HttpStatusCode.BadRequest when message.Contains("API key", StringComparison.OrdinalIgnoreCase) => "A chave da API não é válida. Confirma-a no painel do assistente.",
            HttpStatusCode.BadRequest => $"O Gemini recusou o pedido{(message.Length > 0 ? ": " + message : ".")}",
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "A chave da API não foi aceite, ou não tem acesso a este modelo.",
            HttpStatusCode.NotFound => "O Gemini não encontrou o modelo pedido.",
            HttpStatusCode.TooManyRequests => "Atingiste o limite de pedidos do Gemini. Espera um pouco e tenta outra vez.",
            >= HttpStatusCode.InternalServerError => "O Gemini está com problemas neste momento. Tenta outra vez daqui a pouco.",
            _ => $"O Gemini respondeu com um erro ({(int)status}).",
        };
    }

    private static void WriteParts(Utf8JsonWriter json, string text)
    {
        json.WriteStartArray("parts");
        json.WriteStartObject();
        json.WriteString("text", text);
        json.WriteEndObject();
        json.WriteEndArray();
    }

    private static void WriteContent(Utf8JsonWriter json, string role, string text)
    {
        json.WriteStartObject();
        json.WriteString("role", role);
        WriteParts(json, text);
        json.WriteEndObject();
    }

    // The answer: { reply, tasks[], actions[] }, with the choices spelled out so the model can't invent others.
    private static void WriteSchema(Utf8JsonWriter json)
    {
        static void Type(Utf8JsonWriter j, string type) => j.WriteString("type", type);
        static void Strings(Utf8JsonWriter j, string name)
        {
            j.WriteStartObject(name);
            Type(j, "ARRAY");
            j.WriteStartObject("items");
            Type(j, "STRING");
            j.WriteEndObject();
            j.WriteEndObject();
        }
        static void Text(Utf8JsonWriter j, string name, params string[] choices)
        {
            j.WriteStartObject(name);
            Type(j, "STRING");
            if (choices.Length > 0)
            {
                j.WriteStartArray("enum");
                foreach (var c in choices)
                    j.WriteStringValue(c);
                j.WriteEndArray();
            }
            j.WriteEndObject();
        }

        json.WriteStartObject();
        Type(json, "OBJECT");
        json.WriteStartObject("properties");
        Text(json, "reply");

        json.WriteStartObject("tasks");
        Type(json, "ARRAY");
        json.WriteStartObject("items");
        Type(json, "OBJECT");
        json.WriteStartObject("properties");
        Text(json, "title");
        Text(json, "notes");
        Text(json, "when", "Inbox", "Today", "Evening", "Tomorrow", "Date", "Anytime", "Someday");
        Text(json, "date");
        Text(json, "deadline");
        Text(json, "reminder");
        Text(json, "list");
        Text(json, "repeat", "None", "Daily", "Weekly", "Monthly", "Yearly");
        Strings(json, "tags");
        Strings(json, "subtasks");
        json.WriteEndObject();
        json.WriteStartArray("required");
        json.WriteStringValue("title");
        json.WriteEndArray();
        json.WriteEndObject();
        json.WriteEndObject();

        json.WriteStartObject("actions");
        Type(json, "ARRAY");
        json.WriteStartObject("items");
        Type(json, "OBJECT");
        json.WriteStartObject("properties");
        Text(json, "type", "complete", "reschedule");
        Text(json, "taskId");
        Text(json, "when", "Today", "Evening", "Tomorrow", "Date", "Anytime", "Someday");
        Text(json, "date");
        json.WriteEndObject();
        json.WriteStartArray("required");
        json.WriteStringValue("type");
        json.WriteStringValue("taskId");
        json.WriteEndArray();
        json.WriteEndObject();
        json.WriteEndObject();

        json.WriteEndObject();
        json.WriteStartArray("required");
        json.WriteStringValue("reply");
        json.WriteEndArray();
        json.WriteEndObject();
    }
}
