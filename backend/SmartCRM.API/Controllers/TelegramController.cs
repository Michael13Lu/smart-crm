using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Controllers;

public record TelegramStatusDto(bool Enabled, bool Connected, string? BotUsername, int DigestHour, string TimeZone);
public record TelegramLinkDto(string Url, string Code, DateTime ExpiresAt);

/// <summary>
/// Linking a user's Telegram chat to the CRM bot and the bot's webhook.
/// Linking: the CRM gives a one-time code → the user opens t.me/bot?start=CODE → Telegram calls the webhook
/// with "/start CODE" from their chat → the chat is stored. Only the bot token is configured (TELEGRAM_BOT_TOKEN).
/// </summary>
[ApiController]
[Route("api/telegram")]
public class TelegramController(
    AppDbContext db, ITelegramClient telegram, NoteVoiceQueue voiceQueue, IConfiguration config, ILogger<TelegramController> log) : ControllerBase
{
    private static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(15);

    private string CurrentUserId =>
        User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)!;

    [HttpGet]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<TelegramStatusDto>> Status()
    {
        var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == CurrentUserId);
        return Ok(new TelegramStatusDto(telegram.IsConfigured, user.TelegramChatId is not null,
            await telegram.GetBotUsernameAsync(), DigestService.Hour, DigestService.Zone.Id));
    }

    /// <summary>A one-time link that connects the caller's Telegram chat (valid 15 minutes).</summary>
    [HttpPost("link")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<TelegramLinkDto>> CreateLink()
    {
        if (!telegram.IsConfigured) return BadRequest(new { message = "Telegram is not set up on the server (TELEGRAM_BOT_TOKEN)." });
        var bot = await telegram.GetBotUsernameAsync();
        if (bot is null) return StatusCode(502, new { message = "Could not reach Telegram. Check the bot token." });

        var user = await db.Users.FirstAsync(u => u.Id == CurrentUserId);
        user.TelegramLinkCode = Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant();
        user.TelegramLinkCodeExpiresAt = DateTime.UtcNow.Add(CodeLifetime);
        await db.SaveChangesAsync();
        return Ok(new TelegramLinkDto($"https://t.me/{bot}?start={user.TelegramLinkCode}", user.TelegramLinkCode, user.TelegramLinkCodeExpiresAt.Value));
    }

    [HttpDelete]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> Disconnect()
    {
        var user = await db.Users.FirstAsync(u => u.Id == CurrentUserId);
        user.TelegramChatId = null;
        user.TelegramLinkCode = null;
        user.TelegramLinkCodeExpiresAt = null;
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Sends today's digest (or a short "all clear") to the caller right now.</summary>
    [HttpPost("test")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> SendTest([FromServices] DigestService digest)
    {
        var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == CurrentUserId);
        if (user.TelegramChatId is not { } chat) return BadRequest(new { message = "Connect Telegram first." });
        var text = await digest.BuildAsync(user.Id, DateTime.UtcNow)
                   ?? "<b>Smart CRM</b>\nNothing overdue or due today ✨";
        return await telegram.SendMessageAsync(chat, text)
            ? NoContent()
            : StatusCode(502, new { message = "Telegram did not accept the message." });
    }

    /// <summary>Updates from Telegram. Answers 200 to anything valid, so Telegram does not retry.</summary>
    [HttpPost("webhook")]
    [AllowAnonymous]
    public async Task<IActionResult> Webhook([FromBody] JsonElement update)
    {
        var expected = TelegramClient.WebhookSecret(config["Jwt:Secret"] ?? "");
        if (!Request.Headers.TryGetValue("X-Telegram-Bot-Api-Secret-Token", out var got)
            || !CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(got.ToString()), System.Text.Encoding.UTF8.GetBytes(expected)))
            return Unauthorized();

        if (!update.TryGetProperty("message", out var message)
            || !message.TryGetProperty("chat", out var chat)
            || !chat.TryGetProperty("id", out var chatIdEl))
            return Ok();

        var chatId = chatIdEl.GetInt64();
        var text = (message.TryGetProperty("text", out var textEl) ? textEl.GetString() : null)?.Trim() ?? "";
        // A voice message, or an audio file (say, a call recording) sent as a file
        JsonElement? voice = message.TryGetProperty("voice", out var v) ? v : message.TryGetProperty("audio", out var a) ? a : null;
        if (text.Length == 0 && voice is null) return Ok();

        if (text.StartsWith("/start", StringComparison.OrdinalIgnoreCase))
        {
            var code = text.Length > 6 ? text[6..].Trim() : "";
            var user = code.Length == 0 ? null
                : await db.Users.FirstOrDefaultAsync(u => u.TelegramLinkCode == code && u.TelegramLinkCodeExpiresAt > DateTime.UtcNow && u.IsActive);
            if (user is null)
            {
                await telegram.SendMessageAsync(chatId, "This link is not valid or has expired. Open Smart CRM → Settings → Telegram and press <b>Connect</b> again.");
                return Ok();
            }
            // One chat belongs to one CRM user
            foreach (var other in await db.Users.Where(u => u.TelegramChatId == chatId && u.Id != user.Id).ToListAsync())
                other.TelegramChatId = null;
            user.TelegramChatId = chatId;
            user.TelegramLinkCode = null;
            user.TelegramLinkCodeExpiresAt = null;
            await db.SaveChangesAsync();
            log.LogInformation("Telegram connected for a user");
            await telegram.SendMessageAsync(chatId,
                $"✅ Connected to Smart CRM as <b>{System.Net.WebUtility.HtmlEncode(user.FullName)}</b>.\nEvery morning at {DigestService.Hour}:00 you get what is overdue, due today and unpaid.\n{NotesHelp} Send /stop to turn it all off.");
            return Ok();
        }

        if (text.Equals("/stop", StringComparison.OrdinalIgnoreCase))
        {
            var users = await db.Users.Where(u => u.TelegramChatId == chatId).ToListAsync();
            foreach (var u in users) u.TelegramChatId = null;
            await db.SaveChangesAsync();
            await telegram.SendMessageAsync(chatId, "Notifications are off and notes are no longer saved. Connect again from Smart CRM → Settings.");
            return Ok();
        }

        var owner = await db.Users.Where(u => u.TelegramChatId == chatId && u.IsActive).Select(u => u.Id).FirstOrDefaultAsync();
        if (owner is null)
        {
            await telegram.SendMessageAsync(chatId, "I am the Smart CRM bot. Connect from Smart CRM → Settings → Telegram first: then I send the morning digest and save your notes.");
            return Ok();
        }

        if (text.StartsWith('/'))
        {
            await telegram.SendMessageAsync(chatId, $"{NotesHelp} /stop turns off the digest and the notes.");
            return Ok();
        }

        return await SaveNote(owner, chatId, text, voice, message);
    }

    private const string NotesHelp = "📝 Send me any text or voice message: it is saved to <b>Inbox</b> in Smart CRM (voice is turned into text).";

    /// <summary>A note from the bot: text at once; a voice message waits in the Inbox while it is turned into text.</summary>
    private async Task<IActionResult> SaveNote(string userId, long chatId, string text, JsonElement? voice, JsonElement message)
    {
        if (voice is not { } file)
        {
            if (text.Length > NotesController.MaxText) text = text[..NotesController.MaxText];
            db.Notes.Add(new Note { UserId = userId, Text = text, Source = NoteSource.Telegram, TelegramChatId = chatId });
            await db.SaveChangesAsync();
            await telegram.SendMessageAsync(chatId, "📝 Saved to Inbox.");
            return Ok();
        }

        var fileId = file.TryGetProperty("file_id", out var f) ? f.GetString() : null;
        if (string.IsNullOrEmpty(fileId)) return Ok();
        var size = file.TryGetProperty("file_size", out var s) && s.TryGetInt64(out var n) ? n : 0;
        int? seconds = file.TryGetProperty("duration", out var d) && d.TryGetInt32(out var sec) ? sec : null;
        // An audio file can carry a caption: it becomes the start of the note
        var caption = (message.TryGetProperty("caption", out var c) ? c.GetString() : null)?.Trim() ?? "";
        if (caption.Length > 2000) caption = caption[..2000];

        var note = new Note
        {
            UserId = userId,
            Text = caption,
            Source = NoteSource.TelegramVoice,
            VoiceFileId = fileId,
            VoiceSeconds = seconds,
            TelegramChatId = chatId,
            VoiceState = NoteVoiceState.Pending,
        };
        if (size > NoteVoice.MaxTelegramBytes)
        {
            note.VoiceState = NoteVoiceState.Failed;
            note.VoiceError = "the recording is larger than Telegram lets a bot download (20 MB)";
        }
        db.Notes.Add(note);
        await db.SaveChangesAsync();

        if (note.VoiceState == NoteVoiceState.Pending)
        {
            voiceQueue.Enqueue(note.Id);
            await telegram.SendMessageAsync(chatId, "🎙 Saved to Inbox. Turning it into text…");
        }
        else
            await telegram.SendMessageAsync(chatId, $"⚠️ Saved to Inbox, but {note.VoiceError}: it will not be turned into text.");
        return Ok();
    }
}
