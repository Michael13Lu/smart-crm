using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace SmartCRM.API.Services;

/// <summary>Turns a voice message into text. Swapped for a fake in tests.</summary>
public interface ISpeechToText
{
    /// <summary>False when the provider's key is not set: voice notes are then kept but not transcribed.</summary>
    bool IsConfigured { get; }
    /// <summary>What the speech model needs that is missing, in words for the user (the environment variable).</summary>
    string NotConfiguredReason { get; }
    /// <summary>The transcript; throws <see cref="SpeechException"/> with a message for the user.</summary>
    Task<string> TranscribeAsync(byte[] audio, string fileName, CancellationToken ct = default);
}

/// <param name="TryLater">true = a limit or a passing failure: the same voice can be tried again in a while.</param>
public sealed class SpeechException(string message, bool tryLater = false) : Exception(message)
{
    public bool TryLater { get; } = tryLater;
}

/// <summary>
/// Groq's Whisper (OpenAI-compatible /audio/transcriptions), with the same GROQ_API_KEY as "check the order".
/// whisper-large-v3 by default: Groq recommends it over the turbo model when accuracy matters (Russian, Hebrew).
/// The language is not set, so it is detected per message. Groq's free plan has daily limits (about 100 requests).
/// </summary>
public sealed class GroqSpeechToText(HttpClient http, ILogger<GroqSpeechToText> log) : ISpeechToText
{
    public const string ModelVariable = "GROQ_SPEECH_MODEL";
    public const string BuiltInModel = "whisper-large-v3";
    /// <summary>Groq's limit for a file sent directly (free plan).</summary>
    public const int MaxBytes = 25 * 1024 * 1024;

    private static string? Key => Environment.GetEnvironmentVariable(GroqJobAnalyzer.Key)?.Trim() is { Length: > 0 } k ? k : null;
    private static string Model => Environment.GetEnvironmentVariable(ModelVariable)?.Trim() is { Length: > 0 } m ? m : BuiltInModel;

    public bool IsConfigured => Key is not null;
    public string NotConfiguredReason => $"voice notes are not set up: add {GroqJobAnalyzer.Key} in the hosting settings";

    public async Task<string> TranscribeAsync(byte[] audio, string fileName, CancellationToken ct = default)
    {
        if (!IsConfigured) throw new SpeechException(NotConfiguredReason);
        if (audio.Length > MaxBytes) throw new SpeechException("the recording is longer than the speech model takes (25 MB)");

        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(audio);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, "file", SpeechFileName(fileName));
        form.Add(new StringContent(Model), "model");
        form.Add(new StringContent("json"), "response_format");
        form.Add(new StringContent("0"), "temperature");

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.groq.com/openai/v1/audio/transcriptions") { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Key);
        HttpResponseMessage res;
        try
        {
            res = await http.SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            log.LogWarning("Groq speech request failed: {Error}", ex.GetType().Name);
            throw new SpeechException("could not reach Groq", tryLater: true);
        }

        using (res)
        {
            if (res.IsSuccessStatusCode)
            {
                var json = await res.Content.ReadFromJsonAsync<JsonElement>(ct);
                return json.TryGetProperty("text", out var t) ? (t.GetString() ?? "").Trim() : "";
            }
            log.LogWarning("Groq speech returned {Status}", (int)res.StatusCode);
            throw res.StatusCode switch
            {
                HttpStatusCode.Unauthorized => new SpeechException($"Groq did not accept the key: check {GroqJobAnalyzer.Key}"),
                HttpStatusCode.TooManyRequests => new SpeechException("Groq's free limit is used up for now", tryLater: true),
                HttpStatusCode.RequestEntityTooLarge => new SpeechException("the recording is too long for the speech model"),
                HttpStatusCode.NotFound or HttpStatusCode.Forbidden => new SpeechException($"the speech model {Model} is not available on Groq ({ModelVariable})"),
                HttpStatusCode.BadRequest => new SpeechException("Groq could not read this recording"),
                _ when (int)res.StatusCode >= 500 => new SpeechException("Groq is not answering right now", tryLater: true),
                _ => new SpeechException($"Groq answered with an error ({(int)res.StatusCode})"),
            };
        }
    }

    /// <summary>Telegram names voice files "*.oga"; Groq lists "ogg" among its formats, not "oga" (same Ogg container).</summary>
    public static string SpeechFileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "voice.ogg";
        return name.EndsWith(".oga", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".opus", StringComparison.OrdinalIgnoreCase)
            ? Path.ChangeExtension(name, ".ogg")
            : name;
    }
}
