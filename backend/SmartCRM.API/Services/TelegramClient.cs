using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SmartCRM.API.Services;

/// <summary>The Bot API calls the CRM makes. Swapped for a fake in tests.</summary>
public interface ITelegramClient
{
    /// <summary>False when TELEGRAM_BOT_TOKEN is not set: the feature is then switched off.</summary>
    bool IsConfigured { get; }
    Task<string?> GetBotUsernameAsync(CancellationToken ct = default);
    Task<bool> SendMessageAsync(long chatId, string html, CancellationToken ct = default);
    Task<bool> SetWebhookAsync(string url, string secretToken, CancellationToken ct = default);
    /// <summary>A file a user sent to the bot (a voice message), by its file id; null if Telegram does not give it.</summary>
    Task<TelegramFile?> DownloadFileAsync(string fileId, CancellationToken ct = default);
}

/// <param name="Name">The file's name with its extension (e.g. "file_12.oga"): the speech model reads the format from it.</param>
public sealed record TelegramFile(byte[] Bytes, string Name);

public sealed class TelegramClient(HttpClient http, ILogger<TelegramClient> log) : ITelegramClient
{
    private readonly string? _token = Environment.GetEnvironmentVariable("TELEGRAM_BOT_TOKEN")?.Trim();
    private string? _username;

    public bool IsConfigured => !string.IsNullOrEmpty(_token);

    // The token is part of the URL: never log the URL itself.
    private string Url(string method) => $"https://api.telegram.org/bot{_token}/{method}";

    public async Task<string?> GetBotUsernameAsync(CancellationToken ct = default)
    {
        if (!IsConfigured) return null;
        if (_username is not null) return _username;
        try
        {
            var me = await http.GetFromJsonAsync<JsonElement>(Url("getMe"), ct);
            _username = me.GetProperty("result").GetProperty("username").GetString();
        }
        catch (Exception ex)
        {
            log.LogWarning("Telegram getMe failed: {Error}", ex.GetType().Name);
        }
        return _username;
    }

    public Task<bool> SendMessageAsync(long chatId, string html, CancellationToken ct = default) =>
        Call("sendMessage", new { chat_id = chatId, text = html, parse_mode = "HTML", disable_web_page_preview = true }, ct);

    public Task<bool> SetWebhookAsync(string url, string secretToken, CancellationToken ct = default) =>
        Call("setWebhook", new { url, secret_token = secretToken, allowed_updates = new[] { "message" } }, ct);

    /// <summary>The Bot API gives files up to 20 MB: getFile names the path, then the file is read from it.</summary>
    public async Task<TelegramFile?> DownloadFileAsync(string fileId, CancellationToken ct = default)
    {
        if (!IsConfigured) return null;
        try
        {
            var res = await http.PostAsJsonAsync(Url("getFile"), new { file_id = fileId }, ct);
            if (!res.IsSuccessStatusCode)
            {
                log.LogWarning("Telegram getFile returned {Status}", (int)res.StatusCode);
                return null;
            }
            var json = await res.Content.ReadFromJsonAsync<JsonElement>(ct);
            var path = json.GetProperty("result").TryGetProperty("file_path", out var p) ? p.GetString() : null;
            if (string.IsNullOrEmpty(path)) return null;
            // The token is part of this URL too: never log it.
            var bytes = await http.GetByteArrayAsync($"https://api.telegram.org/file/bot{_token}/{path}", ct);
            return new TelegramFile(bytes, Path.GetFileName(path));
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            log.LogWarning("Telegram file download failed: {Error}", ex.GetType().Name);
            return null;
        }
    }

    private async Task<bool> Call(string method, object body, CancellationToken ct)
    {
        if (!IsConfigured) return false;
        try
        {
            var res = await http.PostAsJsonAsync(Url(method), body, ct);
            if (!res.IsSuccessStatusCode)
                log.LogWarning("Telegram {Method} returned {Status}", method, (int)res.StatusCode);
            return res.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            log.LogWarning("Telegram {Method} failed: {Error}", method, ex.GetType().Name);
            return false;
        }
    }

    /// <summary>
    /// Secret Telegram echoes in the X-Telegram-Bot-Api-Secret-Token header of webhook calls.
    /// Derived from the server's JWT secret, so there is nothing extra to configure.
    /// </summary>
    public static string WebhookSecret(string jwtSecret) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(jwtSecret + ":telegram-webhook")))[..40];
}
