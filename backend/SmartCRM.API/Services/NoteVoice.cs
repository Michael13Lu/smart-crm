using System.Net;
using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Services;

/// <summary>
/// Transcribes voice notes sent to the bot: downloads the voice from Telegram, asks the speech model,
/// writes the text into the note and sends it back to the chat. A limit or a passing failure is retried later;
/// after <see cref="MaxAttempts"/> tries the note is marked failed (it can be retried from the Inbox).
/// </summary>
public sealed class NoteVoice(AppDbContext db, ITelegramClient telegram, ISpeechToText speech, ILogger<NoteVoice> log)
{
    public const int MaxAttempts = 3;
    /// <summary>Telegram gives bots files up to 20 MB.</summary>
    public const int MaxTelegramBytes = 20 * 1024 * 1024;
    private const int MaxReplyChars = 3500;

    /// <summary>Tries one note. True when it ended (transcribed or failed for good), false when it waits for a retry.</summary>
    public async Task<bool> TranscribeAsync(Guid noteId, CancellationToken ct = default)
    {
        var note = await db.Notes.FirstOrDefaultAsync(n => n.Id == noteId, ct);
        if (note is null || note.VoiceState != NoteVoiceState.Pending || note.VoiceFileId is null) return true;

        note.VoiceAttempts++;
        note.UpdatedAt = DateTime.UtcNow;
        try
        {
            if (!speech.IsConfigured) throw new SpeechException(speech.NotConfiguredReason);
            var file = await telegram.DownloadFileAsync(note.VoiceFileId, ct)
                       ?? throw new SpeechException("Telegram did not give the voice file", tryLater: true);
            var transcript = await speech.TranscribeAsync(file.Bytes, file.Name, ct);

            // A caption sent with an audio file stays first
            note.Text = string.Join("\n\n", new[] { note.Text, transcript }.Where(s => !string.IsNullOrWhiteSpace(s))).Trim();
            if (note.Text.Length > 10000) note.Text = note.Text[..10000];
            note.VoiceState = NoteVoiceState.Done;
            note.VoiceError = null;
            await db.SaveChangesAsync(ct);
            await Reply(note, transcript.Length == 0
                ? "🎙 Saved to Inbox, but no words were heard in the voice message."
                : $"📝 Saved to Inbox:\n\n<i>{WebUtility.HtmlEncode(Shorten(transcript))}</i>", ct);
            return true;
        }
        catch (SpeechException ex)
        {
            note.VoiceError = ex.Message.Length > 300 ? ex.Message[..300] : ex.Message;
            var final = !ex.TryLater || note.VoiceAttempts >= MaxAttempts;
            if (final) note.VoiceState = NoteVoiceState.Failed;
            await db.SaveChangesAsync(ct);
            log.LogWarning("Voice note not transcribed (try {Attempt}): {Reason}", note.VoiceAttempts, ex.Message);
            if (final)
                await Reply(note, $"⚠️ The voice message is saved in Smart CRM → Inbox, but it was not turned into text: {WebUtility.HtmlEncode(ex.Message)}. You can try again from the Inbox.", ct);
            return final;
        }
    }

    /// <summary>Every voice note still waiting (new ones, and ones that hit a limit). Returns how many were tried.</summary>
    public async Task<int> TranscribePendingAsync(CancellationToken ct = default)
    {
        var ids = await db.Notes.AsNoTracking()
            .Where(n => n.VoiceState == NoteVoiceState.Pending && n.VoiceAttempts < MaxAttempts)
            .OrderBy(n => n.CreatedAt).Select(n => n.Id).Take(20).ToListAsync(ct);
        foreach (var id in ids) await TranscribeAsync(id, ct);
        return ids.Count;
    }

    private async Task Reply(Note note, string html, CancellationToken ct)
    {
        if (note.TelegramChatId is { } chat) await telegram.SendMessageAsync(chat, html, ct);
    }

    private static string Shorten(string s) => s.Length <= MaxReplyChars ? s : s[..MaxReplyChars] + "…";
}

/// <summary>Voice notes waiting to be transcribed, handed from the webhook to the background worker.</summary>
public sealed class NoteVoiceQueue
{
    private readonly Channel<Guid> _channel = Channel.CreateUnbounded<Guid>();
    public void Enqueue(Guid noteId) => _channel.Writer.TryWrite(noteId);
    public ChannelReader<Guid> Reader => _channel.Reader;
}

/// <summary>
/// Transcribes voice notes right after they arrive, so the webhook answers Telegram at once.
/// Every few minutes it also retries the ones that hit a limit, and on start the ones left from before a restart.
/// </summary>
public sealed class NoteVoiceWorker(NoteVoiceQueue queue, IServiceScopeFactory scopes, ILogger<NoteVoiceWorker> log) : BackgroundService
{
    private static readonly TimeSpan RetryEvery = TimeSpan.FromMinutes(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken); // let startup and migrations finish
        await Run(v => v.TranscribePendingAsync(stoppingToken));
        while (!stoppingToken.IsCancellationRequested)
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            wait.CancelAfter(RetryEvery);
            try
            {
                var id = await queue.Reader.ReadAsync(wait.Token);
                await Run(v => v.TranscribeAsync(id, stoppingToken));
            }
            catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
            {
                await Run(v => v.TranscribePendingAsync(stoppingToken));
            }
        }
    }

    private async Task Run(Func<NoteVoice, Task> work)
    {
        try
        {
            using var scope = scopes.CreateScope();
            await work(scope.ServiceProvider.GetRequiredService<NoteVoice>());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Voice note transcription failed");
        }
    }
}
