using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace SmartCRM.API.Services;

/// <summary>
/// A provider with an OpenAI-compatible chat API (Groq, Gemini). Runs only when the user presses the button:
/// nothing is sent automatically. The key is read from the provider's environment variable (hosting settings only).
/// </summary>
public abstract class OpenAiCompatibleAnalyzer(HttpClient http, ILogger log) : IJobAnalyzer
{
    public abstract string Provider { get; }
    public abstract string Name { get; }
    public abstract string KeyVariable { get; }
    public abstract IReadOnlyList<string> FallbackPreference { get; }
    /// <summary>Ends with a slash: "chat/completions" and "models" are added to it.</summary>
    protected abstract string BaseUrl { get; }
    protected abstract string BuiltInModel { get; }
    /// <summary>The environment variable that changes the default model.</summary>
    protected abstract string ModelVariable { get; }
    /// <summary>True for a model that writes text (not speech, images, embeddings, safety classifiers).</summary>
    protected abstract bool IsChatModel(string id);
    /// <summary>Adds the provider's own request settings (token limit, reasoning, seed).</summary>
    protected abstract void Tune(Dictionary<string, object> body, string model);
    /// <summary>The model id as the chat API takes it.</summary>
    protected virtual string ModelId(string listed) => listed;

    private string? Key => Environment.GetEnvironmentVariable(KeyVariable)?.Trim() is { Length: > 0 } k ? k : null;

    public bool IsConfigured => Key is not null;
    public string DefaultModel => Environment.GetEnvironmentVariable(ModelVariable)?.Trim() is { Length: > 0 } m ? m : BuiltInModel;

    // The model lists change rarely: read at most once an hour per provider
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> ModelLocks = new();
    private static readonly ConcurrentDictionary<string, (IReadOnlyList<string> Models, DateTime ReadAt)> ModelCache = new();

    public async Task<IReadOnlyList<string>> ModelsAsync(CancellationToken ct = default)
    {
        if (!IsConfigured) return [];
        var gate = ModelLocks.GetOrAdd(Provider, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        var cached = ModelCache.TryGetValue(Provider, out var c) ? c.Models : [];
        try
        {
            if (cached.Count > 0 && DateTime.UtcNow - c.ReadAt < TimeSpan.FromHours(1)) return cached;
            using var request = new HttpRequestMessage(HttpMethod.Get, BaseUrl + "models");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Key);
            using var res = await http.SendAsync(request, ct);
            if (!res.IsSuccessStatusCode)
            {
                log.LogWarning("{Provider} model list returned {Status}", Name, (int)res.StatusCode);
                return cached;
            }
            var json = await res.Content.ReadFromJsonAsync<JsonElement>(ct);
            var models = json.GetProperty("data").EnumerateArray()
                .Where(m => !(m.TryGetProperty("active", out var a) && a.ValueKind == JsonValueKind.False))
                .Select(m => ModelId(m.GetProperty("id").GetString() ?? ""))
                .Where(id => JobAnalysisModels.IsValidId(id) && IsChatModel(id))
                .Distinct().Order(StringComparer.Ordinal).ToList();
            ModelCache[Provider] = (models, DateTime.UtcNow);
            return models;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            log.LogWarning("{Provider} model list failed: {Error}", Name, ex.GetType().Name);
            return cached;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<JobAnalysis> AnalyzeAsync(JobAnalysisInput input, string model, CancellationToken ct = default)
    {
        if (!IsConfigured) throw new JobAnalysisException($"the server has no {KeyVariable}: {Name} is not set up", tryAnotherModel: false);
        var messages = new object[]
        {
            new { role = "system", content = JobAnalysisPrompt.System(input.Language) },
            new { role = "user", content = JobAnalysisPrompt.User(input) },
        };

        // JSON mode first; a model that does not offer it gets the same request without it (the prompt asks for JSON anyway)
        var text = await Ask(model, messages, jsonMode: true, ct) ?? await Ask(model, messages, jsonMode: false, ct)
                   ?? throw new JobAnalysisException("the model did not answer, try again");
        var analysis = JobAnalysisPrompt.Parse(text, model, input.Budget)
                       ?? throw new JobAnalysisException("the model's answer could not be read, try again");
        return analysis with { Provider = Provider, Language = input.Language };
    }

    public async Task<string> WriteLetterAsync(ClientLetterInput input, string model, CancellationToken ct = default)
    {
        if (!IsConfigured) throw new JobAnalysisException($"the server has no {KeyVariable}: {Name} is not set up", tryAnotherModel: false);
        var messages = new object[]
        {
            new { role = "system", content = ClientLetterPrompt.System(input.Language) },
            new { role = "user", content = ClientLetterPrompt.User(input) },
        };
        var text = await Ask(model, messages, jsonMode: true, ct) ?? await Ask(model, messages, jsonMode: false, ct)
                   ?? throw new JobAnalysisException("the model did not answer, try again");
        return ClientLetterPrompt.Parse(text) ?? throw new JobAnalysisException("the model's answer could not be read, try again");
    }

    public async Task<string> AskJsonAsync(string system, string user, string model, CancellationToken ct = default)
    {
        if (!IsConfigured) throw new JobAnalysisException($"the server has no {KeyVariable}: {Name} is not set up", tryAnotherModel: false);
        var messages = new object[] { new { role = "system", content = system }, new { role = "user", content = user } };
        return await Ask(model, messages, jsonMode: true, ct) ?? await Ask(model, messages, jsonMode: false, ct)
               ?? throw new JobAnalysisException("the model did not answer, try again");
    }

    public async Task<string> ChatAsync(string system, IReadOnlyList<ChatTurn> turns, string model, CancellationToken ct = default)
    {
        if (!IsConfigured) throw new JobAnalysisException($"the server has no {KeyVariable}: {Name} is not set up", tryAnotherModel: false);
        var messages = new List<object> { new { role = "system", content = system } };
        messages.AddRange(turns.Select(t => (object)new { role = t.Role == "assistant" ? "assistant" : "user", content = t.Text }));
        var text = await Ask(model, messages.ToArray(), jsonMode: false, ct, temperature: 0.4);
        return string.IsNullOrWhiteSpace(text) ? throw new JobAnalysisException("the model did not answer, try again") : text.Trim();
    }

    /// <summary>The answer's text; null when the request was refused for its JSON mode (then asked again without it).</summary>
    private async Task<string?> Ask(string model, object[] messages, bool jsonMode, CancellationToken ct, double temperature = 0)
    {
        // Temperature 0 for checks and letters: the same listing gets (nearly) the same answer
        var body = new Dictionary<string, object>
        {
            ["model"] = model,
            ["messages"] = messages,
            ["temperature"] = temperature,
        };
        Tune(body, model);
        if (jsonMode) body["response_format"] = new { type = "json_object" };

        using var request = new HttpRequestMessage(HttpMethod.Post, BaseUrl + "chat/completions") { Content = JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Key);
        HttpResponseMessage res;
        try
        {
            res = await http.SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            log.LogWarning("{Provider} request failed: {Error}", Name, ex.GetType().Name);
            throw new JobAnalysisException($"could not reach {Name}, try again", tryAnotherModel: false, ex);
        }

        using (res)
        {
            if (res.IsSuccessStatusCode)
            {
                var json = await res.Content.ReadFromJsonAsync<JsonElement>(ct);
                var choice = json.GetProperty("choices")[0];
                return choice.GetProperty("message").TryGetProperty("content", out var c) ? c.GetString() : null;
            }

            var status = (int)res.StatusCode;
            var error = await res.Content.ReadAsStringAsync(ct);
            log.LogWarning("{Provider} returned {Status}", Name, status);
            // Gemini answers a wrong key with 400 "API key not valid"
            if (res.StatusCode is HttpStatusCode.Unauthorized
                || (res.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Forbidden && error.Contains("API key", StringComparison.OrdinalIgnoreCase)))
                throw new JobAnalysisException($"{Name} did not accept the key: check {KeyVariable}", tryAnotherModel: false);
            if (res.StatusCode == HttpStatusCode.TooManyRequests)
                throw new JobAnalysisException($"{Name}'s free limit is used up for now: try again in a minute (or tomorrow if the daily limit is reached)", limitReached: true);
            if (res.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden)
                throw new JobAnalysisException($"the model {model} is not available on {Name}: choose another in Settings");
            if (res.StatusCode == HttpStatusCode.BadRequest && jsonMode) return null;
            if (res.StatusCode == HttpStatusCode.RequestEntityTooLarge)
                throw new JobAnalysisException("the text is too long for the model: paste only the job description");
            throw new JobAnalysisException($"{Name} answered with an error ({status}), try again");
        }
    }
}

/// <summary>Groq: open models (gpt-oss, Qwen), free within Groq's free-tier limits. The default provider.</summary>
public sealed class GroqJobAnalyzer(HttpClient http, ILogger<GroqJobAnalyzer> log) : OpenAiCompatibleAnalyzer(http, log)
{
    public const string Id = "groq";
    public const string Key = "GROQ_API_KEY";
    public const string BuiltIn = "openai/gpt-oss-120b";
    public static readonly string[] Preference = ["openai/gpt-oss-20b", "qwen/qwen3.8-27b", "llama-3.3-70b-versatile"];

    /// <summary>
    /// Not for this task: speech, text-to-speech, safety classifiers, "compound" (it searches the web itself), and allam
    /// (a small 7B model with a 4K context, too short for the prompt and a listing).
    /// </summary>
    private static readonly string[] NotForChat = ["whisper", "tts", "guard", "compound", "orpheus", "playai", "distil", "allam"];

    public override string Provider => Id;
    public override string Name => "Groq";
    public override string KeyVariable => Key;
    public override IReadOnlyList<string> FallbackPreference => Preference;
    protected override string BaseUrl => "https://api.groq.com/openai/v1/";
    protected override string BuiltInModel => BuiltIn;
    protected override string ModelVariable => "GROQ_MODEL";

    protected override bool IsChatModel(string id) => !NotForChat.Any(x => id.Contains(x, StringComparison.OrdinalIgnoreCase));

    protected override void Tune(Dictionary<string, object> body, string model)
    {
        body["max_completion_tokens"] = 4000;
        body["seed"] = 7;
        if (model.StartsWith("openai/gpt-oss", StringComparison.OrdinalIgnoreCase)) body["reasoning_effort"] = "medium";
    }
}

/// <summary>
/// Google Gemini through its OpenAI-compatible API, on the free tier of Google AI Studio (GEMINI_API_KEY). On that tier
/// Google may use what is sent to improve its products: the listings are public job posts.
/// </summary>
public sealed class GeminiJobAnalyzer(HttpClient http, ILogger<GeminiJobAnalyzer> log) : OpenAiCompatibleAnalyzer(http, log)
{
    public const string Id = "gemini";
    public const string Key = "GEMINI_API_KEY";
    public const string BuiltIn = "gemini-3.5-flash-lite";
    public static readonly string[] Preference = ["gemini-3.5-flash-lite", "gemini-3.6-flash", "gemini-3.8-flash", "gemini-3.1-flash-lite"];

    /// <summary>
    /// The only Gemini models offered: general text models that Google's pricing page lists as free (checked
    /// 2026-12-07). The key's list also has paid ones (pro, gemini-4 carbon/neon/argon), deprecated ones that Google
    /// reroutes (2.5), previews, "-latest" aliases, and models for other jobs (transcribe, image, video, decisions).
    /// A model missing from the key's list is not offered even if it is here.
    /// </summary>
    public static readonly string[] Free =
        ["gemini-3.5-flash-lite", "gemini-3.6-flash", "gemini-3.8-flash", "gemini-3.1-flash-lite", "gemini-4-hydrogen"];

    public override string Provider => Id;
    public override string Name => "Gemini";
    public override string KeyVariable => Key;
    public override IReadOnlyList<string> FallbackPreference => Preference;
    protected override string BaseUrl => "https://generativelanguage.googleapis.com/v1beta/openai/";
    protected override string BuiltInModel => BuiltIn;
    protected override string ModelVariable => "GEMINI_MODEL";

    // The list may name models "models/gemini-…"; the chat API takes the bare id
    protected override string ModelId(string listed) => listed.StartsWith("models/", StringComparison.Ordinal) ? listed[7..] : listed;

    protected override bool IsChatModel(string id) => Free.Contains(id, StringComparer.OrdinalIgnoreCase) || id == DefaultModel;

    protected override void Tune(Dictionary<string, object> body, string model)
    {
        // Gemini counts its thinking in the output tokens
        body["max_tokens"] = 8000;
        body["reasoning_effort"] = "medium";
    }
}
