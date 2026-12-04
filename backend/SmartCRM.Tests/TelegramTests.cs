using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartCRM.API.Services;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.Tests;

public class TelegramTests(CrmApp app) : IClassFixture<CrmApp>
{
    private record Status(bool Enabled, bool Connected, string? BotUsername);
    private record Link(string Url, string Code);

    private string Secret => TelegramClient.WebhookSecret(app.Services.GetRequiredService<IConfiguration>()["Jwt:Secret"]!);

    private Task<HttpResponseMessage> Webhook(long chatId, string text, string? secret = "")
    {
        var client = app.CreateClient();
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/telegram/webhook")
        {
            Content = System.Net.Http.Json.JsonContent.Create(new { update_id = 1, message = new { message_id = 1, chat = new { id = chatId }, text } }),
        };
        if (secret is not null) req.Headers.Add("X-Telegram-Bot-Api-Secret-Token", secret == "" ? Secret : secret);
        return client.SendAsync(req);
    }

    /// <summary>A fresh Manager whose Telegram chat is linked.</summary>
    private async Task<(HttpClient client, string email)> LinkedManager(long chatId)
    {
        var email = $"tg{chatId}@example.com";
        var admin = await app.ClientFor(CrmApp.Admin);
        await admin.PostJson("/api/users", new { email, fullName = $"Manager {chatId}", role = "Manager", password = "Start12345" });
        var client = await app.ClientFor(email, "Start12345");
        var link = await (await client.PostAsync("/api/telegram/link", null)).Read<Link>();
        Assert.Equal(HttpStatusCode.OK, (await Webhook(chatId, $"/start {link.Code}")).StatusCode);
        return (client, email);
    }

    private async Task<int> RunDigest(DateTime nowUtc)
    {
        using var scope = app.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<DigestService>().SendDueAsync(nowUtc);
    }

    // 07:00 UTC is 09:00 in Israel (winter), after the default 08:00 digest hour
    private static DateTime Morning(int day) => new(2031, 1, day, 7, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Linking_with_the_start_code_connects_the_chat_once()
    {
        var client = await app.ClientFor(CrmApp.Manager);
        var before = await (await client.GetAsync("/api/telegram")).Read<Status>();
        Assert.True(before.Enabled);
        Assert.False(before.Connected);

        var link = await (await client.PostAsync("/api/telegram/link", null)).Read<Link>();
        Assert.Equal($"https://t.me/smartcrm_test_bot?start={link.Code}", link.Url);

        await Webhook(1001, $"/start {link.Code}");
        Assert.True((await (await client.GetAsync("/api/telegram")).Read<Status>()).Connected);
        Assert.Contains(app.Telegram.To(1001), m => m.Contains("Connected"));

        // The code is single-use: another chat cannot take it over
        await Webhook(1002, $"/start {link.Code}");
        Assert.Contains(app.Telegram.To(1002), m => m.Contains("not valid"));
        await app.WithDb(async db => Assert.Equal(1001, (await db.Users.SingleAsync(u => u.Email == CrmApp.Manager)).TelegramChatId));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong-secret")]
    public async Task The_webhook_refuses_calls_without_the_secret(string? secret)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Webhook(2001, "/start whatever", secret)).StatusCode);
    }

    [Fact]
    public async Task An_expired_code_does_not_link()
    {
        var admin = await app.ClientFor(CrmApp.Admin);
        var link = await (await admin.PostAsync("/api/telegram/link", null)).Read<Link>();
        await app.WithDb(async db =>
            (await db.Users.SingleAsync(u => u.Email == CrmApp.Admin)).TelegramLinkCodeExpiresAt = DateTime.UtcNow.AddMinutes(-1));

        await Webhook(3001, $"/start {link.Code}");
        Assert.False((await (await admin.GetAsync("/api/telegram")).Read<Status>()).Connected);
    }

    [Fact]
    public async Task Stop_and_disconnect_turn_notifications_off()
    {
        var (client, _) = await LinkedManager(4001);
        await Webhook(4001, "/stop");
        Assert.False((await (await client.GetAsync("/api/telegram")).Read<Status>()).Connected);

        var (other, _) = await LinkedManager(4002);
        Assert.Equal(HttpStatusCode.NoContent, (await other.DeleteAsync("/api/telegram")).StatusCode);
        Assert.False((await (await other.GetAsync("/api/telegram")).Read<Status>()).Connected);
    }

    [Fact]
    public async Task Viewers_cannot_link_telegram()
    {
        var viewer = await app.ClientFor(CrmApp.Viewer);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsync("/api/telegram/link", null)).StatusCode);
    }

    [Fact]
    public async Task The_morning_digest_goes_out_once_a_day_with_unpaid_orders()
    {
        var (client, _) = await LinkedManager(5001);
        var title = $"Digest order <b>&{Guid.NewGuid():N}";
        await client.PostJson("/api/projects", new { title, currency = "USD", agreedPrice = 700, status = "Delivered" });

        Assert.True(await RunDigest(Morning(6)) >= 1);
        var message = app.Telegram.To(5001).Last();
        Assert.Contains("Waiting for payment", message);
        Assert.Contains(System.Net.WebUtility.HtmlEncode(title), message); // client text is escaped
        Assert.DoesNotContain(title, message);

        var count = app.Telegram.To(5001).Count;
        await RunDigest(Morning(6).AddHours(3));
        Assert.Equal(count, app.Telegram.To(5001).Count); // not twice the same day

        await RunDigest(Morning(7));
        Assert.Equal(count + 1, app.Telegram.To(5001).Count); // next day again
    }

    [Fact]
    public async Task No_digest_before_the_digest_hour_or_for_disabled_users()
    {
        var (_, email) = await LinkedManager(6001);
        await RunDigest(new DateTime(2031, 2, 1, 4, 0, 0, DateTimeKind.Utc)); // 06:00 in Israel
        Assert.DoesNotContain(app.Telegram.To(6001), m => m.Contains("Smart CRM ·"));

        await app.WithDb(async db => (await db.Users.SingleAsync(u => u.Email == email)).IsActive = false);
        await RunDigest(new DateTime(2031, 2, 1, 7, 0, 0, DateTimeKind.Utc));
        Assert.DoesNotContain(app.Telegram.To(6001), m => m.Contains("Smart CRM ·"));
    }

    [Fact]
    public async Task Send_test_delivers_a_message_now()
    {
        var (client, _) = await LinkedManager(7001);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/telegram/test", null)).StatusCode);
        Assert.Contains(app.Telegram.To(7001), m => m.Contains("Smart CRM"));
    }
}
