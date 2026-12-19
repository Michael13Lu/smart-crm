using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;

namespace SmartCRM.Tests;

public class NotesTests(CrmApp app) : IClassFixture<CrmApp>
{
    private record NoteDto(
        Guid Id, string Text, NoteSource Source, int? VoiceSeconds, NoteVoiceState VoiceState, string? VoiceError,
        Guid? ProspectId, string? ProspectName, string? Topic, bool IsArchived, bool InInbox, DateTime CreatedAt);
    private record TopicDto(string Topic, int Count);
    private record SummaryDto(int Inbox, List<TopicDto> Topics);
    private record ProspectDto(Guid Id, string Name);
    private record Link(string Url, string Code);

    private static string Unique(string s) => $"{s} {Guid.NewGuid():N}"[..(s.Length + 9)];

    private string Secret => TelegramClient.WebhookSecret(app.Services.GetRequiredService<IConfiguration>()["Jwt:Secret"]!);

    private Task<HttpResponseMessage> Webhook(long chatId, object message)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/telegram/webhook")
        {
            Content = System.Net.Http.Json.JsonContent.Create(new { update_id = 1, message }),
        };
        req.Headers.Add("X-Telegram-Bot-Api-Secret-Token", Secret);
        return app.CreateClient().SendAsync(req);
    }

    private Task<HttpResponseMessage> Text(long chatId, string text) =>
        Webhook(chatId, new { message_id = 1, chat = new { id = chatId }, text });

    private Task<HttpResponseMessage> Voice(long chatId, string fileId, int duration = 7, long size = 9000) =>
        Webhook(chatId, new { message_id = 2, chat = new { id = chatId }, voice = new { file_id = fileId, duration, mime_type = "audio/ogg", file_size = size } });

    /// <summary>A fresh Manager whose Telegram chat is linked.</summary>
    private async Task<HttpClient> LinkedManager(long chatId)
    {
        var email = $"notes{chatId}@example.com";
        var admin = await app.ClientFor(CrmApp.Admin);
        await admin.PostJson("/api/users", new { email, fullName = $"Notes {chatId}", role = "Manager", password = "Start12345" });
        var client = await app.ClientFor(email, "Start12345");
        var link = await (await client.PostAsync("/api/telegram/link", null)).Read<Link>();
        await Text(chatId, $"/start {link.Code}");
        return client;
    }

    private async Task TranscribePending()
    {
        using var scope = app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<NoteVoice>().TranscribePendingAsync();
    }

    private static async Task<List<NoteDto>> Inbox(HttpClient c) => await (await c.GetAsync("/api/notes")).Read<List<NoteDto>>();

    [Fact]
    public async Task A_note_is_written_filed_under_a_topic_or_business_and_archived()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var res = await manager.PostJson("/api/notes", new { text = "  Ask the dentist about no-shows  " });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var note = await res.Read<NoteDto>();
        Assert.Equal("Ask the dentist about no-shows", note.Text);
        Assert.True(note.InInbox);
        Assert.Contains(await Inbox(manager), n => n.Id == note.Id);

        // Filed under a topic: out of the Inbox; the user's own spelling of the topic is kept
        var filed = await (await manager.PutJson($"/api/notes/{note.Id}", new { text = note.Text, topic = "  Dental   clinics " })).Read<NoteDto>();
        Assert.Equal("Dental clinics", filed.Topic);
        Assert.False(filed.InInbox);
        Assert.DoesNotContain(await Inbox(manager), n => n.Id == note.Id);
        var second = await (await manager.PostJson("/api/notes", new { text = "Second", topic = "dental CLINICS" })).Read<NoteDto>();
        Assert.Equal("Dental clinics", second.Topic);
        var byTopic = await (await manager.GetAsync("/api/notes?topic=dental%20clinics")).Read<List<NoteDto>>();
        Assert.Equal(2, byTopic.Count(n => n.Id == note.Id || n.Id == second.Id));
        var summary = await (await manager.GetAsync("/api/notes/summary")).Read<SummaryDto>();
        Assert.Contains(summary.Topics, t => t.Topic == "Dental clinics" && t.Count >= 2);

        // Filed under a business: shown on the business
        var p = await (await manager.PostJson("/api/prospects", new { name = Unique("Smile clinic"), city = "Holon" })).Read<ProspectDto>();
        var onBusiness = await (await manager.PutJson($"/api/notes/{note.Id}", new { text = "Edited", prospectId = p.Id })).Read<NoteDto>();
        Assert.Equal(p.Name, onBusiness.ProspectName);
        Assert.Null(onBusiness.Topic);
        var list = await (await manager.GetAsync($"/api/notes?prospectId={p.Id}")).Read<List<NoteDto>>();
        Assert.Equal("Edited", Assert.Single(list).Text);

        // Archived: out of the lists, kept under "archived", can come back
        await manager.PostAsync($"/api/notes/{note.Id}/archive", null);
        Assert.Empty(await (await manager.GetAsync($"/api/notes?prospectId={p.Id}")).Read<List<NoteDto>>());
        Assert.Contains(await (await manager.GetAsync("/api/notes?view=archived")).Read<List<NoteDto>>(), n => n.Id == note.Id);
        await manager.PostAsync($"/api/notes/{note.Id}/unarchive", null);

        // The business deleted: the note stays and goes back to the Inbox
        Assert.Equal(HttpStatusCode.NoContent, (await manager.DeleteAsync($"/api/prospects/{p.Id}")).StatusCode);
        Assert.Contains(await Inbox(manager), n => n.Id == note.Id);

        Assert.Equal(HttpStatusCode.NoContent, (await manager.DeleteAsync($"/api/notes/{note.Id}")).StatusCode);
        Assert.DoesNotContain(await (await manager.GetAsync("/api/notes?view=all")).Read<List<NoteDto>>(), n => n.Id == note.Id);
    }

    [Fact]
    public async Task Notes_are_private_even_from_admins()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var note = await (await manager.PostJson("/api/notes", new { text = "My own thought" })).Read<NoteDto>();

        var admin = await app.ClientFor(CrmApp.Admin);
        Assert.DoesNotContain(await (await admin.GetAsync("/api/notes?view=all")).Read<List<NoteDto>>(), n => n.Id == note.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutJson($"/api/notes/{note.Id}", new { text = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/notes/{note.Id}")).StatusCode);

        // A viewer has their own notes too
        var viewer = await app.ClientFor(CrmApp.Viewer);
        Assert.Equal(HttpStatusCode.Created, (await viewer.PostJson("/api/notes", new { text = "Viewer note" })).StatusCode);
    }

    [Fact]
    public async Task Empty_or_unknown_filing_is_refused()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostJson("/api/notes", new { text = "   " })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostJson("/api/notes", new { text = "x", prospectId = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostJson("/api/notes", new { text = "x", topic = new string('t', 101) })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.CreateClient().GetAsync("/api/notes")).StatusCode);
    }

    [Fact]
    public async Task A_text_message_to_the_bot_lands_in_the_inbox()
    {
        var client = await LinkedManager(8001);
        Assert.Equal(HttpStatusCode.OK, (await Text(8001, "Call the bakery back on Monday")).StatusCode);
        var note = Assert.Single(await Inbox(client), n => n.Text == "Call the bakery back on Monday");
        Assert.Equal(NoteSource.Telegram, note.Source);
        Assert.Contains(app.Telegram.To(8001), m => m.Contains("Saved to Inbox"));

        // Commands are not notes; an unlinked chat saves nothing
        await Text(8001, "/help");
        Assert.DoesNotContain(await Inbox(client), n => n.Text == "/help");
        await Text(8099, "Stranger's text");
        await app.WithDb(async db => Assert.False(await db.Notes.AnyAsync(n => n.Text == "Stranger's text")));
        Assert.Contains(app.Telegram.To(8099), m => m.Contains("Connect"));
    }

    [Fact]
    public async Task A_voice_message_is_saved_then_turned_into_text_and_sent_back()
    {
        var client = await LinkedManager(8101);
        app.Telegram.Files["voice-1"] = new TelegramFile("audio-1"u8.ToArray(), "file_12.oga");
        app.Speech.Transcripts["audio-1"] = "The owner said <b>evenings</b> are busy";

        Assert.Equal(HttpStatusCode.OK, (await Voice(8101, "voice-1", duration: 12)).StatusCode);
        var waiting = Assert.Single(await Inbox(client), n => n.Source == NoteSource.TelegramVoice);
        Assert.Equal(NoteVoiceState.Pending, waiting.VoiceState);
        Assert.Equal(12, waiting.VoiceSeconds);
        Assert.Contains(app.Telegram.To(8101), m => m.Contains("Turning it into text"));

        await TranscribePending();
        var done = Assert.Single(await Inbox(client), n => n.Id == waiting.Id);
        Assert.Equal(NoteVoiceState.Done, done.VoiceState);
        Assert.Equal("The owner said <b>evenings</b> are busy", done.Text);
        Assert.Contains("file_12.oga", app.Speech.FileNames);
        Assert.Equal("file_12.ogg", GroqSpeechToText.SpeechFileName("file_12.oga")); // Telegram's .oga goes to Groq as .ogg
        Assert.Equal("call.m4a", GroqSpeechToText.SpeechFileName("call.m4a"));
        var reply = app.Telegram.To(8101).Last();
        Assert.Contains("&lt;b&gt;evenings", reply); // the transcript is escaped in the bot's reply

        // Only the file id is kept, never the audio
        await app.WithDb(async db => Assert.Equal("voice-1", (await db.Notes.SingleAsync(n => n.Id == waiting.Id)).VoiceFileId));
    }

    [Fact]
    public async Task A_limit_is_retried_and_a_failure_can_be_tried_again_from_the_inbox()
    {
        var client = await LinkedManager(8201);
        app.Telegram.Files["voice-2"] = new TelegramFile("audio-2"u8.ToArray(), "file_13.oga");
        await Voice(8201, "voice-2");
        var id = Assert.Single(await Inbox(client), n => n.Source == NoteSource.TelegramVoice).Id;

        try
        {
            app.Speech.Failure = new SpeechException("Groq's free limit is used up for now", tryLater: true);
            await TranscribePending();
            var waiting = Assert.Single(await Inbox(client), n => n.Id == id);
            Assert.Equal(NoteVoiceState.Pending, waiting.VoiceState); // will be tried again
            await TranscribePending();
            await TranscribePending();
            var failed = Assert.Single(await Inbox(client), n => n.Id == id);
            Assert.Equal(NoteVoiceState.Failed, failed.VoiceState); // gave up after 3 tries
            Assert.Contains("limit", failed.VoiceError);
            Assert.Contains(app.Telegram.To(8201), m => m.Contains("was not turned into text"));
        }
        finally
        {
            app.Speech.Failure = null;
        }

        var again = await (await client.PostAsync($"/api/notes/{id}/transcribe", null)).Read<NoteDto>();
        Assert.Equal(NoteVoiceState.Pending, again.VoiceState);
        await TranscribePending();
        Assert.Equal(NoteVoiceState.Done, Assert.Single(await Inbox(client), n => n.Id == id).VoiceState);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync($"/api/notes/{id}/transcribe", null)).StatusCode);
    }

    [Fact]
    public async Task Without_a_speech_key_the_voice_is_kept_and_the_reason_shown()
    {
        var client = await LinkedManager(8301);
        app.Telegram.Files["voice-3"] = new TelegramFile("audio-3"u8.ToArray(), "file_14.oga");
        try
        {
            app.Speech.IsConfigured = false;
            await Voice(8301, "voice-3");
            await TranscribePending();
        }
        finally
        {
            app.Speech.IsConfigured = true;
        }
        var note = Assert.Single(await Inbox(client), n => n.Source == NoteSource.TelegramVoice);
        Assert.Equal(NoteVoiceState.Failed, note.VoiceState);
        Assert.Contains("GROQ_API_KEY", note.VoiceError);

        // A recording over Telegram's 20 MB bot limit is not even tried
        await Voice(8301, "voice-big", size: 21L * 1024 * 1024);
        var big = Assert.Single(await Inbox(client), n => n.Source == NoteSource.TelegramVoice && n.Id != note.Id);
        Assert.Equal(NoteVoiceState.Failed, big.VoiceState);
        Assert.Contains("20 MB", big.VoiceError);
    }
}
