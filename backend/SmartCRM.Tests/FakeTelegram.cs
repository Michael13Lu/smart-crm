using System.Collections.Concurrent;
using SmartCRM.API.Services;

namespace SmartCRM.Tests;

public sealed class FakeTelegram : ITelegramClient
{
    public ConcurrentQueue<(long ChatId, string Text)> Sent { get; } = new();
    public bool IsConfigured => true;
    public Task<string?> GetBotUsernameAsync(CancellationToken ct = default) => Task.FromResult<string?>("smartcrm_test_bot");
    public Task<bool> SetWebhookAsync(string url, string secretToken, CancellationToken ct = default) => Task.FromResult(true);

    public Task<bool> SendMessageAsync(long chatId, string html, CancellationToken ct = default)
    {
        Sent.Enqueue((chatId, html));
        return Task.FromResult(true);
    }

    public List<string> To(long chatId) => Sent.Where(m => m.ChatId == chatId).Select(m => m.Text).ToList();
}
