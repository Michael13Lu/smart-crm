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
}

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
