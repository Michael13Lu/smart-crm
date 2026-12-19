using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Controllers;

public record NoteDto(
    Guid Id, string Text, NoteSource Source, int? VoiceSeconds, NoteVoiceState VoiceState, string? VoiceError,
    Guid? ProspectId, string? ProspectName, string? Topic, bool IsArchived, bool InInbox, DateTime CreatedAt, DateTime UpdatedAt);

/// <param name="ProspectId">File it under this business at once (from the business page).</param>
public record CreateNoteRequest(string? Text, Guid? ProspectId = null, string? Topic = null);
/// <summary>The note's text and where it is filed. Empty business and topic = back in the Inbox.</summary>
public record UpdateNoteRequest(string? Text, Guid? ProspectId, string? Topic);
public record NoteTopicDto(string Topic, int Count);
/// <param name="Inbox">Notes still to sort.</param>
/// <param name="Topics">The user's topics with their notes that are not archived.</param>
public record NotesSummaryDto(int Inbox, List<NoteTopicDto> Topics);

/// <summary>
/// Quick notes: thoughts typed here or sent to the Telegram bot (text or voice). New notes wait in the Inbox until
/// they are filed under a business or a topic, or archived. Every note is private to its owner — admins included.
/// </summary>
[ApiController]
[Route("api/notes")]
[Authorize]
public partial class NotesController(AppDbContext db, NoteVoiceQueue voiceQueue) : ControllerBase
{
    public const int MaxText = 10000;
    public const int MaxTopic = 100;

    private string CurrentUserId =>
        User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)!;

    private IQueryable<Note> Mine => db.Notes.Where(n => n.UserId == CurrentUserId);

    /// <param name="view">inbox (default) · active (not archived) · archived. With a business or a topic the default is active.</param>
    /// <param name="q">Words in the text.</param>
    [HttpGet]
    public async Task<ActionResult<List<NoteDto>>> List(
        [FromQuery] string? view, [FromQuery] Guid? prospectId, [FromQuery] string? topic, [FromQuery] string? q, CancellationToken ct)
    {
        var query = Mine.AsNoTracking();
        if (prospectId is { } pid) query = query.Where(n => n.ProspectId == pid);
        var t = CleanTopic(topic);
        if (t is not null) query = query.Where(n => n.Topic != null && n.Topic.ToLower() == t.ToLower());

        var mode = (view ?? (prospectId is null && t is null ? "inbox" : "active")).ToLowerInvariant();
        query = mode switch
        {
            "inbox" => query.Where(n => !n.IsArchived && n.ProspectId == null && n.Topic == null),
            "active" => query.Where(n => !n.IsArchived),
            "archived" => query.Where(n => n.IsArchived),
            _ => query,
        };
        if (!string.IsNullOrWhiteSpace(q))
        {
            var words = q.Trim().ToLower();
            query = query.Where(n => n.Text.ToLower().Contains(words));
        }

        var notes = await query.OrderByDescending(n => n.CreatedAt).Take(300)
            .Select(n => new { Note = n, ProspectName = n.Prospect != null ? n.Prospect.Name : null })
            .ToListAsync(ct);
        return notes.Select(x => ToDto(x.Note, x.ProspectName)).ToList();
    }

    [HttpGet("summary")]
    public async Task<ActionResult<NotesSummaryDto>> Summary(CancellationToken ct)
    {
        var inbox = await Mine.CountAsync(n => !n.IsArchived && n.ProspectId == null && n.Topic == null, ct);
        var topics = await Mine.Where(n => !n.IsArchived && n.Topic != null)
            .GroupBy(n => n.Topic!).Select(g => new NoteTopicDto(g.Key, g.Count()))
            .ToListAsync(ct);
        return new NotesSummaryDto(inbox, topics.OrderBy(x => x.Topic, StringComparer.OrdinalIgnoreCase).ToList());
    }

    [HttpPost]
    public async Task<ActionResult<NoteDto>> Create(CreateNoteRequest request, CancellationToken ct)
    {
        var text = (request.Text ?? "").Trim();
        if (text.Length == 0) return BadRequest(new { message = "Write the note first." });
        if (text.Length > MaxText) return BadRequest(new { message = $"A note can be up to {MaxText} characters." });
        var filing = await Filing(request.ProspectId, request.Topic, ct);
        if (filing.Error is not null) return filing.Error;

        var note = new Note
        {
            UserId = CurrentUserId,
            Text = text,
            Source = NoteSource.Web,
            ProspectId = request.ProspectId,
            Topic = filing.Topic,
        };
        db.Notes.Add(note);
        await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(List), null, ToDto(note, filing.ProspectName));
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<NoteDto>> Update(Guid id, UpdateNoteRequest request, CancellationToken ct)
    {
        var note = await Mine.FirstOrDefaultAsync(n => n.Id == id, ct);
        if (note is null) return NotFound();
        var text = (request.Text ?? "").Trim();
        // A voice note may stay empty while it waits for its text
        if (text.Length == 0 && note.VoiceState is not (NoteVoiceState.Pending or NoteVoiceState.Failed))
            return BadRequest(new { message = "The note cannot be empty: archive or delete it instead." });
        if (text.Length > MaxText) return BadRequest(new { message = $"A note can be up to {MaxText} characters." });
        var filing = await Filing(request.ProspectId, request.Topic, ct);
        if (filing.Error is not null) return filing.Error;

        note.Text = text;
        note.ProspectId = request.ProspectId;
        note.Topic = filing.Topic;
        note.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return ToDto(note, filing.ProspectName);
    }

    [HttpPost("{id:guid}/archive")]
    public Task<ActionResult<NoteDto>> Archive(Guid id, CancellationToken ct) => SetArchived(id, true, ct);

    [HttpPost("{id:guid}/unarchive")]
    public Task<ActionResult<NoteDto>> Unarchive(Guid id, CancellationToken ct) => SetArchived(id, false, ct);

    /// <summary>Tries the transcription of a voice note again (after a limit or an error).</summary>
    [HttpPost("{id:guid}/transcribe")]
    public async Task<ActionResult<NoteDto>> Transcribe(Guid id, CancellationToken ct)
    {
        var note = await Mine.Include(n => n.Prospect).FirstOrDefaultAsync(n => n.Id == id, ct);
        if (note is null) return NotFound();
        if (note.VoiceFileId is null) return BadRequest(new { message = "This note has no voice message." });
        if (note.VoiceState == NoteVoiceState.Done) return BadRequest(new { message = "This voice message is already in text." });
        note.VoiceState = NoteVoiceState.Pending;
        note.VoiceAttempts = 0;
        note.VoiceError = null;
        note.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        voiceQueue.Enqueue(note.Id);
        return ToDto(note, note.Prospect?.Name);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var note = await Mine.FirstOrDefaultAsync(n => n.Id == id, ct);
        if (note is null) return NotFound();
        db.Notes.Remove(note);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task<ActionResult<NoteDto>> SetArchived(Guid id, bool archived, CancellationToken ct)
    {
        var note = await Mine.Include(n => n.Prospect).FirstOrDefaultAsync(n => n.Id == id, ct);
        if (note is null) return NotFound();
        note.IsArchived = archived;
        note.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return ToDto(note, note.Prospect?.Name);
    }

    /// <summary>Checks the business exists and tidies the topic: the user's existing spelling wins ("dental" → "Dental").</summary>
    private async Task<(ActionResult? Error, string? Topic, string? ProspectName)> Filing(Guid? prospectId, string? topic, CancellationToken ct)
    {
        string? prospectName = null;
        if (prospectId is { } pid)
        {
            prospectName = await db.Prospects.Where(p => p.Id == pid).Select(p => p.Name).FirstOrDefaultAsync(ct);
            if (prospectName is null) return (BadRequest(new { message = "That business no longer exists." }), null, null);
        }
        var t = CleanTopic(topic);
        if (t is not null && t.Length > MaxTopic) return (BadRequest(new { message = $"A topic can be up to {MaxTopic} characters." }), null, null);
        if (t is not null)
        {
            var lower = t.ToLower();
            t = await Mine.Where(n => n.Topic != null && n.Topic.ToLower() == lower).Select(n => n.Topic).FirstOrDefaultAsync(ct) ?? t;
        }
        return (null, t, prospectName);
    }

    private static string? CleanTopic(string? topic)
    {
        if (string.IsNullOrWhiteSpace(topic)) return null;
        return Spaces().Replace(topic.Trim(), " ");
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    private static NoteDto ToDto(Note n, string? prospectName) => new(
        n.Id, n.Text, n.Source, n.VoiceSeconds, n.VoiceState, n.VoiceError,
        n.ProspectId, prospectName, n.Topic, n.IsArchived, n.InInbox, n.CreatedAt, n.UpdatedAt);
}
