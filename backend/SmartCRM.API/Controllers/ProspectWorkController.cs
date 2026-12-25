using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Controllers;

public record ContactDto(
    Guid Id, ContactKind Kind, ContactOutcome Outcome, DateTime OccurredAt, string Text, bool Automatic, Guid? MeetingId,
    string CreatedByName, DateTime CreatedAt, string? EditedByName, DateTime? EditedAt);

/// <param name="OccurredAtLocal">Israel time; empty = now.</param>
/// <param name="PlanFollowUp">false = keep the next contact date as it is.</param>
public record LogContactRequest(ContactKind Kind, ContactOutcome Outcome, string? Text, DateTime? OccurredAtLocal = null, bool PlanFollowUp = true);
public record EditContactRequest(string? Text, ContactOutcome Outcome);
public record DoNotContactRequest(string? Reason);

public record MeetingDto(
    Guid Id, Guid ProspectId, string ProspectName, MeetingState State, DateTime StartsAt, DateTime FirstStartsAt, int RescheduleCount,
    int DurationMinutes, string? Location, string? Participants, string Language,
    string? Goal, string? Facts, string? Assumptions, string? Intro, string? Questions, string? Offers,
    string? Summary, string? Agreements, string? OpenQuestions, string? Impressions,
    string? NextStep, DateTime? NextStepAt, Guid? NextStepTaskId, DateTime? HeldAt, DateTime CreatedAt, DateTime UpdatedAt);

/// <param name="StartsAtLocal">Israel time, e.g. 2026-12-10T10:00.</param>
public record CreateMeetingRequest(DateTime StartsAtLocal, int? DurationMinutes, string? Location, string? Participants, string? Language);
/// <summary>The meeting's texts: the preparation before, the summary after. The time is changed with "move".</summary>
public record SaveMeetingRequest(
    int? DurationMinutes, string? Location, string? Participants, string? Language,
    string? Goal, string? Facts, string? Assumptions, string? Intro, string? Questions, string? Offers,
    string? Summary, string? Agreements, string? OpenQuestions, string? Impressions);
public record MoveMeetingRequest(DateTime StartsAtLocal, string? Reason);
/// <param name="NoNextStep">true = nothing more to do (they declined); otherwise a next step and its date are required.</param>
public record HoldMeetingRequest(
    string? Summary, string? Agreements, string? OpenQuestions, string? Impressions,
    string? NextStep, DateTime? NextStepAtLocal, bool NoNextStep = false);
public record CancelMeetingRequest(bool NoShow, string? Reason);
public record LanguageRequest(string? Language);
public record TextDto(string Text);

/// <summary>How far businesses got. Each stage counts everyone who reached it or went further.</summary>
public record FunnelRowDto(string Key, string Label, int Total, int Contacted, int Replied, int Meetings, int Proposals, int Won, int DoNotContact);
/// <summary>Of the businesses contacted in a score band, how many replied: is the score telling the truth?</summary>
public record ScoreBandDto(string Band, int Contacted, int Replied);
public record FunnelDto(FunnelRowDto All, List<FunnelRowDto> ByGroup, List<ScoreBandDto> ByScore);

/// <summary>
/// Working with a business after it is found: the communication log, "do not contact", meetings
/// (prepared before, summed up after), the suggested score and the funnel. Nothing is sent to the business from here.
/// </summary>
public record ProspectDraftDto(Guid Id, string Channel, string Language, string Text, string AuthorName, DateTime UpdatedAt);

[ApiController]
[Route("api/prospects")]
[Authorize]
public class ProspectWorkController(AppDbContext db) : ControllerBase
{
    private string CurrentUserId =>
        User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)
        ?? throw new UnauthorizedAccessException();

    private async Task<string> CurrentUserNameAsync() =>
        (await db.Users.AsNoTracking().Where(u => u.Id == CurrentUserId).Select(u => u.FullName).FirstOrDefaultAsync())?.Trim() ?? "";

    // ---------- Drafts prepared by AI assistants ----------

    /// <summary>The messages assistants prepared for this business, one per channel, newest first. Never sent by the CRM.</summary>
    [HttpGet("{id:guid}/drafts")]
    public async Task<ActionResult<IEnumerable<ProspectDraftDto>>> Drafts(Guid id, CancellationToken ct)
    {
        if (!await db.Prospects.AnyAsync(p => p.Id == id, ct)) return NotFound();
        return Ok(await db.ProspectDrafts.AsNoTracking().Where(d => d.ProspectId == id).OrderByDescending(d => d.UpdatedAt)
            .Select(d => new ProspectDraftDto(d.Id, d.Channel, d.Language, d.Text, d.AuthorName, d.UpdatedAt)).ToListAsync(ct));
    }

    /// <summary>Throws a draft away (sent, or not wanted).</summary>
    [HttpDelete("{id:guid}/drafts/{draftId:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> DeleteDraft(Guid id, Guid draftId, CancellationToken ct)
    {
        var deleted = await db.ProspectDrafts.Where(d => d.Id == draftId && d.ProspectId == id).ExecuteDeleteAsync(ct);
        return deleted == 0 ? NotFound() : NoContent();
    }

    // ---------- Communication log ----------

    /// <summary>The log of one business, newest first.</summary>
    [HttpGet("{id:guid}/contacts")]
    public async Task<ActionResult<IEnumerable<ContactDto>>> Contacts(Guid id)
    {
        if (!await db.Prospects.AnyAsync(p => p.Id == id)) return NotFound();
        var list = await db.ProspectContacts.AsNoTracking().Where(c => c.ProspectId == id)
            .OrderByDescending(c => c.OccurredAt).ThenByDescending(c => c.CreatedAt).ToListAsync();
        return Ok(list.Select(ToDto));
    }

    /// <summary>
    /// Writes down a call, message, visit or note, with what came of it. A contact plans the next follow-up;
    /// "Refused" marks the business "do not contact".
    /// </summary>
    [HttpPost("{id:guid}/contacts")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ContactDto>> Log(Guid id, [FromBody] LogContactRequest r)
    {
        var p = await db.Prospects.FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();
        if (!Enum.IsDefined(r.Kind) || r.Kind == ContactKind.Meeting) return BadRequest(new { message = "Log a call, message, visit or note. Meetings are planned separately." });
        if (!Enum.IsDefined(r.Outcome)) return BadRequest(new { message = "Unknown outcome." });
        var text = Clean(r.Text, 2000);
        if (r.Kind == ContactKind.Note && text is null) return BadRequest(new { message = "Write the note." });
        if (p.DoNotContact && OutreachRules.ReachesThem(r.Kind) && r.Outcome != ContactOutcome.Refused)
        {
            // They came back on their own: allowed only after the mark is removed, so it is a decision, not a slip.
            return Conflict(new { message = OutreachRules.DoNotContactMessage });
        }

        var now = DateTime.UtcNow;
        DateTime occurred = now;
        if (r.OccurredAtLocal is { } local)
        {
            if (IsraelTime.ToUtc(local) is not { } utc) return BadRequest(new { message = IsraelTime.InvalidTime });
            if (utc > now.AddMinutes(5)) return BadRequest(new { message = "A contact cannot be in the future. Plan a meeting or a follow-up instead." });
            occurred = utc;
        }

        var entry = new ProspectContact
        {
            ProspectId = id, Kind = r.Kind, Outcome = r.Outcome, OccurredAt = occurred, Text = text ?? "",
            CreatedById = CurrentUserId, CreatedByName = await CurrentUserNameAsync(),
        };
        db.ProspectContacts.Add(entry);
        OutreachRules.ApplyContact(p, r.Kind, r.Outcome, now, r.PlanFollowUp);
        if (r.Outcome == ContactOutcome.Refused) await CancelOpenMeetingsAsync(p, "They asked not to be contacted.", now);
        await db.SaveChangesAsync();
        return Ok(ToDto(entry));
    }

    /// <summary>Corrects an entry typed by a person. The entry keeps who changed it and when; system entries stay as they are.</summary>
    [HttpPut("{id:guid}/contacts/{contactId:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ContactDto>> EditContact(Guid id, Guid contactId, [FromBody] EditContactRequest r)
    {
        var c = await db.ProspectContacts.FirstOrDefaultAsync(x => x.Id == contactId && x.ProspectId == id);
        if (c is null) return NotFound();
        if (c.Automatic) return BadRequest(new { message = "Entries written by the system cannot be changed." });
        if (!Enum.IsDefined(r.Outcome)) return BadRequest(new { message = "Unknown outcome." });
        var text = Clean(r.Text, 2000);
        if (c.Kind == ContactKind.Note && text is null) return BadRequest(new { message = "Write the note." });
        if (c.Text == (text ?? "") && c.Outcome == r.Outcome) return Ok(ToDto(c));

        var now = DateTime.UtcNow;
        if (r.Outcome == ContactOutcome.Refused && c.Outcome != ContactOutcome.Refused)
        {
            var p = await db.Prospects.FirstAsync(x => x.Id == id);
            OutreachRules.MarkDoNotContact(p, "Refused", now);
            await CancelOpenMeetingsAsync(p, "They asked not to be contacted.", now);
        }
        c.Text = text ?? "";
        c.Outcome = r.Outcome;
        c.EditedAt = now;
        c.EditedByName = await CurrentUserNameAsync();
        await db.SaveChangesAsync();
        return Ok(ToDto(c));
    }

    /// <summary>Marks the business "do not contact": lost, no follow-ups, no drafts, open meetings cancelled.</summary>
    [HttpPost("{id:guid}/do-not-contact")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> DoNotContact(Guid id, [FromBody] DoNotContactRequest r)
    {
        var p = await db.Prospects.FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();
        var now = DateTime.UtcNow;
        OutreachRules.MarkDoNotContact(p, Clean(r.Reason, 300) ?? "Asked not to be contacted", now);
        await AddSystemEntryAsync(p.Id, ContactKind.Note, $"Marked “do not contact”: {p.DoNotContactReason}", now);
        await CancelOpenMeetingsAsync(p, "They asked not to be contacted.", now);
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Removes the mark (they came back themselves). The log keeps both steps.</summary>
    [HttpPost("{id:guid}/allow-contact")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> AllowContact(Guid id, [FromBody] DoNotContactRequest r)
    {
        var p = await db.Prospects.FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();
        if (!p.DoNotContact) return NoContent();
        var reason = Clean(r.Reason, 300);
        if (reason is null) return BadRequest(new { message = "Say why: for example, “they called back themselves”." });
        var now = DateTime.UtcNow;
        p.DoNotContact = false;
        p.UpdatedAt = now;
        await AddSystemEntryAsync(p.Id, ContactKind.Note, $"“Do not contact” removed: {reason}", now);
        await db.SaveChangesAsync();
        return NoContent();
    }

    // ---------- Score ----------

    /// <summary>A suggested score from the card: need, value and reach with reasons. Saves nothing.</summary>
    [HttpGet("{id:guid}/score-suggestion")]
    public async Task<ActionResult<ScoreSuggestion>> SuggestScore(Guid id)
    {
        var p = await db.Prospects.AsNoTracking().Include(x => x.Group).FirstOrDefaultAsync(x => x.Id == id);
        return p is null ? NotFound()
            : Ok(ProspectScorer.Suggest(p, DateTime.UtcNow, (await ProspectPoints.ForAsync(db, [id])).GetValueOrDefault(id)));
    }

    // ---------- Meetings ----------

    /// <summary>Meetings of one business, the latest first.</summary>
    [HttpGet("{id:guid}/meetings")]
    public async Task<ActionResult<IEnumerable<MeetingDto>>> Meetings(Guid id)
    {
        if (!await db.Prospects.AnyAsync(p => p.Id == id)) return NotFound();
        var list = await db.ProspectMeetings.AsNoTracking().Include(m => m.Prospect)
            .Where(m => m.ProspectId == id).OrderByDescending(m => m.StartsAt).ToListAsync();
        return Ok(list.Select(ToDto));
    }

    /// <summary>Planned meetings of every business, soonest first, including past ones not yet marked as held or cancelled.</summary>
    [HttpGet("meetings")]
    public async Task<ActionResult<IEnumerable<MeetingDto>>> OpenMeetings()
    {
        var list = await db.ProspectMeetings.AsNoTracking().Include(m => m.Prospect)
            .Where(m => m.State == MeetingState.Scheduled).OrderBy(m => m.StartsAt).Take(100).ToListAsync();
        return Ok(list.Select(ToDto));
    }

    /// <summary>
    /// Plans a meeting. Its preparation is drafted at once from the card, the site check, the score and the log;
    /// the user then edits it.
    /// </summary>
    [HttpPost("{id:guid}/meetings")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<MeetingDto>> CreateMeeting(Guid id, [FromBody] CreateMeetingRequest r)
    {
        var p = await db.Prospects.Include(x => x.Group).FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();
        if (p.DoNotContact) return Conflict(new { message = OutreachRules.DoNotContactMessage });
        if (IsraelTime.ToUtc(r.StartsAtLocal) is not { } starts) return BadRequest(new { message = IsraelTime.InvalidTime });
        if (MeetingError(starts, r.DurationMinutes) is { } error) return BadRequest(new { message = error });

        var now = DateTime.UtcNow;
        var lang = ProspectMessages.Languages.Contains(r.Language) ? r.Language! : p.Language;
        var prep = await PrepAsync(p, lang);
        var m = new ProspectMeeting
        {
            ProspectId = id, StartsAt = starts, FirstStartsAt = starts, DurationMinutes = r.DurationMinutes ?? 30,
            Location = Clean(r.Location, 300), Participants = Clean(r.Participants, 300), Language = lang,
            Goal = prep.Goal, Facts = prep.Facts, Assumptions = prep.Assumptions, Intro = prep.Intro, Questions = prep.Questions, Offers = prep.Offers,
            CreatedById = CurrentUserId,
        };
        db.ProspectMeetings.Add(m);
        if (p.Status is < ProspectStatus.Meeting) p.Status = ProspectStatus.Meeting;
        p.NextContactAt = null; // the meeting is the next step; it has its own reminder
        p.UpdatedAt = now;
        await AddSystemEntryAsync(p.Id, ContactKind.Meeting, $"Meeting planned for {When(starts)}{Place(m)}", now, m.Id);
        await db.SaveChangesAsync();
        m.Prospect = p;
        return CreatedAtAction(nameof(Meetings), new { id }, ToDto(m));
    }

    /// <summary>A fresh preparation draft (for example in another language). Saves nothing: the page puts it into the form.</summary>
    [HttpPost("{id:guid}/meetings/{meetingId:guid}/prep")]
    public async Task<ActionResult<MeetingPrepDraft>> Prep(Guid id, Guid meetingId, [FromBody] LanguageRequest r)
    {
        var m = await db.ProspectMeetings.AsNoTracking().FirstOrDefaultAsync(x => x.Id == meetingId && x.ProspectId == id);
        if (m is null) return NotFound();
        var p = await db.Prospects.AsNoTracking().Include(x => x.Group).FirstAsync(x => x.Id == id);
        return Ok(await PrepAsync(p, ProspectMessages.Languages.Contains(r.Language) ? r.Language! : m.Language));
    }

    /// <summary>Saves the meeting's texts: preparation, and after the meeting its summary.</summary>
    [HttpPut("{id:guid}/meetings/{meetingId:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<MeetingDto>> SaveMeeting(Guid id, Guid meetingId, [FromBody] SaveMeetingRequest r)
    {
        var m = await db.ProspectMeetings.Include(x => x.Prospect).FirstOrDefaultAsync(x => x.Id == meetingId && x.ProspectId == id);
        if (m is null) return NotFound();
        if (r.DurationMinutes is < 5 or > 480) return BadRequest(new { message = "Duration: from 5 minutes to 8 hours." });
        if (r.Language is { Length: > 0 } l && !ProspectMessages.Languages.Contains(l)) return BadRequest(new { message = "Language must be he, ru or en." });
        m.DurationMinutes = r.DurationMinutes ?? m.DurationMinutes;
        m.Location = Clean(r.Location, 300);
        m.Participants = Clean(r.Participants, 300);
        m.Language = r.Language is { Length: > 0 } lang ? lang : m.Language;
        m.Goal = Clean(r.Goal, 500);
        m.Facts = Clean(r.Facts, 4000);
        m.Assumptions = Clean(r.Assumptions, 4000);
        m.Intro = Clean(r.Intro, 4000);
        m.Questions = Clean(r.Questions, 4000);
        m.Offers = Clean(r.Offers, 4000);
        m.Summary = Clean(r.Summary, 4000);
        m.Agreements = Clean(r.Agreements, 4000);
        m.OpenQuestions = Clean(r.OpenQuestions, 4000);
        m.Impressions = Clean(r.Impressions, 4000);
        m.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return Ok(ToDto(m));
    }

    /// <summary>Moves a planned meeting. The first date stays, and the move is written to the log.</summary>
    [HttpPost("{id:guid}/meetings/{meetingId:guid}/move")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<MeetingDto>> Move(Guid id, Guid meetingId, [FromBody] MoveMeetingRequest r)
    {
        var m = await db.ProspectMeetings.Include(x => x.Prospect).FirstOrDefaultAsync(x => x.Id == meetingId && x.ProspectId == id);
        if (m is null) return NotFound();
        if (m.State != MeetingState.Scheduled) return BadRequest(new { message = "Only a planned meeting can be moved. Plan a new one instead." });
        if (IsraelTime.ToUtc(r.StartsAtLocal) is not { } starts) return BadRequest(new { message = IsraelTime.InvalidTime });
        if (MeetingError(starts, m.DurationMinutes) is { } error) return BadRequest(new { message = error });
        if (starts == m.StartsAt) return Ok(ToDto(m));

        var now = DateTime.UtcNow;
        var reason = Clean(r.Reason, 300);
        await AddSystemEntryAsync(id, ContactKind.Meeting,
            $"Meeting moved from {When(m.StartsAt)} to {When(starts)}{(reason is null ? "" : $" ({reason})")}", now, m.Id);
        m.StartsAt = starts;
        m.RescheduleCount++;
        m.UpdatedAt = now;
        await db.SaveChangesAsync();
        return Ok(ToDto(m));
    }

    /// <summary>
    /// The meeting took place: its summary is saved, the next step becomes a task with a date and the business's next contact.
    /// Personal impressions are kept apart and never change the score.
    /// </summary>
    [HttpPost("{id:guid}/meetings/{meetingId:guid}/held")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<MeetingDto>> Held(Guid id, Guid meetingId, [FromBody] HoldMeetingRequest r)
    {
        var m = await db.ProspectMeetings.Include(x => x.Prospect).FirstOrDefaultAsync(x => x.Id == meetingId && x.ProspectId == id);
        if (m is null) return NotFound();
        if (m.State is MeetingState.Cancelled or MeetingState.NoShow) return BadRequest(new { message = "This meeting was cancelled. Plan a new one." });
        var now = DateTime.UtcNow;
        if (m.StartsAt > now.AddMinutes(30)) return BadRequest(new { message = "The meeting has not happened yet: it is planned for " + When(m.StartsAt) + "." });

        var summary = Clean(r.Summary, 4000);
        if (summary is null) return BadRequest(new { message = "Write a short summary: what you discussed and what they need." });
        var nextStep = Clean(r.NextStep, 500);
        DateTime? nextAt = null;
        if (!r.NoNextStep)
        {
            if (nextStep is null || r.NextStepAtLocal is null)
                return BadRequest(new { message = "Write the next step and its date — or tick “No next step” if they declined." });
            if (IsraelTime.ToUtc(r.NextStepAtLocal.Value) is not { } at) return BadRequest(new { message = IsraelTime.InvalidTime });
            nextAt = at;
        }

        var p = m.Prospect!;
        var wasHeld = m.State == MeetingState.Held;
        m.State = MeetingState.Held;
        m.HeldAt ??= now;
        m.Summary = summary;
        m.Agreements = Clean(r.Agreements, 4000);
        m.OpenQuestions = Clean(r.OpenQuestions, 4000);
        m.Impressions = Clean(r.Impressions, 4000);
        m.NextStep = r.NoNextStep ? null : nextStep;
        m.NextStepAt = nextAt;
        m.UpdatedAt = now;

        if (nextAt is { } due && nextStep is not null)
        {
            // One task per meeting: summing up again updates it instead of adding another.
            var task = m.NextStepTaskId is { } tid ? await db.Tasks.FirstOrDefaultAsync(t => t.Id == tid) : null;
            if (task is null)
            {
                task = new TaskItem { AssignedToId = CurrentUserId, Priority = TaskPriority.High };
                db.Tasks.Add(task);
                m.NextStepTaskId = task.Id;
            }
            var title = $"{p.Name}: {nextStep}";
            task.Title = title.Length > 300 ? title[..300] : title;
            task.Description = $"Next step after the meeting on {When(m.StartsAt)}." + (m.Agreements is null ? "" : "\nAgreed: " + m.Agreements);
            task.DueDate = due;
            task.RelatedLeadId = p.LeadId;
            task.RelatedProspectId = p.Id;
            task.Status = Core.Entities.TaskStatus.Pending;
            task.UpdatedAt = now;
            if (!p.DoNotContact) p.NextContactAt = due;
        }
        else p.NextContactAt = null;
        if (p.Status is < ProspectStatus.Meeting) p.Status = ProspectStatus.Meeting;
        p.UpdatedAt = now;

        if (!wasHeld)
            await AddSystemEntryAsync(id, ContactKind.Meeting,
                "Meeting held." + (m.NextStep is null ? " No next step." : $" Next: {m.NextStep} by {When(nextAt!.Value)}."), now, m.Id);
        await db.SaveChangesAsync();
        return Ok(ToDto(m));
    }

    /// <summary>Cancelled, or they did not come. The business gets a follow-up tomorrow to arrange another time.</summary>
    [HttpPost("{id:guid}/meetings/{meetingId:guid}/cancel")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<MeetingDto>> Cancel(Guid id, Guid meetingId, [FromBody] CancelMeetingRequest r)
    {
        var m = await db.ProspectMeetings.Include(x => x.Prospect).FirstOrDefaultAsync(x => x.Id == meetingId && x.ProspectId == id);
        if (m is null) return NotFound();
        if (m.State != MeetingState.Scheduled) return BadRequest(new { message = "Only a planned meeting can be cancelled." });
        var now = DateTime.UtcNow;
        var reason = Clean(r.Reason, 300);
        m.State = r.NoShow ? MeetingState.NoShow : MeetingState.Cancelled;
        m.UpdatedAt = now;
        var p = m.Prospect!;
        if (!p.DoNotContact && p.Status is not (ProspectStatus.Won or ProspectStatus.Lost)) p.NextContactAt = now.AddDays(1);
        p.UpdatedAt = now;
        await AddSystemEntryAsync(id, ContactKind.Meeting,
            $"{(r.NoShow ? "They did not come to the meeting" : "Meeting cancelled")} ({When(m.StartsAt)}){(reason is null ? "" : ": " + reason)}", now, m.Id);
        await db.SaveChangesAsync();
        return Ok(ToDto(m));
    }

    /// <summary>A written proposal after the meeting, in the chosen language: what was agreed and what I offer, without internal notes. Not sent.</summary>
    [HttpPost("{id:guid}/meetings/{meetingId:guid}/proposal")]
    public async Task<ActionResult<TextDto>> Proposal(Guid id, Guid meetingId, [FromBody] LanguageRequest r)
    {
        var m = await db.ProspectMeetings.AsNoTracking().Include(x => x.Prospect).FirstOrDefaultAsync(x => x.Id == meetingId && x.ProspectId == id);
        if (m is null) return NotFound();
        if (m.Prospect!.DoNotContact) return Conflict(new { message = OutreachRules.DoNotContactMessage });
        var lang = ProspectMessages.Languages.Contains(r.Language) ? r.Language! : m.Language;
        var catalogue = await db.ServiceOffers.AsNoTracking().OrderBy(o => o.SortOrder).ThenBy(o => o.Name).ToListAsync();
        return Ok(new TextDto(MeetingPrep.Proposal(m.Prospect, m, catalogue, lang, await CurrentUserNameAsync())));
    }

    // ---------- Funnel ----------

    /// <summary>How many businesses reached each stage, overall and per group, and how often each score band replies.</summary>
    [HttpGet("funnel")]
    public async Task<ActionResult<FunnelDto>> Funnel()
    {
        var prospects = await db.Prospects.AsNoTracking()
            .Select(p => new { p.Id, p.GroupId, GroupName = p.Group != null ? p.Group.Name : null, p.Status, p.ContactCount, p.Score, p.DoNotContact })
            .ToListAsync();
        var answered = (await db.ProspectContacts.AsNoTracking()
                .Where(c => c.Outcome == ContactOutcome.Replied || c.Outcome == ContactOutcome.Interested
                            || c.Outcome == ContactOutcome.NotNow || c.Outcome == ContactOutcome.Refused)
                .Select(c => c.ProspectId).Distinct().ToListAsync()).ToHashSet();
        var met = (await db.ProspectMeetings.AsNoTracking().Where(m => m.State == MeetingState.Held)
            .Select(m => m.ProspectId).Distinct().ToListAsync()).ToHashSet();

        // 0 found, 1 contacted, 2 replied, 3 met, 4 proposal, 5 won
        var rows = prospects.Select(p =>
        {
            var stage = p.Status == ProspectStatus.Won ? 5
                : p.Status == ProspectStatus.Proposal ? 4
                : met.Contains(p.Id) ? 3
                : answered.Contains(p.Id) || p.Status is ProspectStatus.Replied or ProspectStatus.Meeting ? 2
                : p.ContactCount > 0 || p.Status == ProspectStatus.Contacted ? 1
                : 0;
            return new FunnelItem(p.GroupId, p.GroupName, p.Score, p.DoNotContact, stage);
        }).ToList();

        static FunnelRowDto Row(string key, string label, IEnumerable<FunnelItem> items)
        {
            var list = items.ToList();
            return new FunnelRowDto(key, label, list.Count,
                list.Count(x => x.Stage >= 1), list.Count(x => x.Stage >= 2), list.Count(x => x.Stage >= 3),
                list.Count(x => x.Stage >= 4), list.Count(x => x.Stage >= 5), list.Count(x => x.DoNotContact));
        }

        var byGroup = rows.GroupBy(r => (r.GroupId, r.GroupName))
            .Select(g => Row(g.Key.GroupId?.ToString() ?? "none", g.Key.GroupName ?? "No group", g))
            .OrderByDescending(r => r.Total).ToList();
        var bands = new (string Band, Func<int?, bool> In)[]
        {
            ("80–100", s => s >= 80), ("60–79", s => s is >= 60 and < 80), ("40–59", s => s is >= 40 and < 60),
            ("0–39", s => s < 40), ("Not scored", s => s is null),
        };
        var contacted = rows.Where(r => r.Stage >= 1).ToList();
        var byScore = bands.Select(b => new ScoreBandDto(b.Band,
            contacted.Count(r => b.In(r.Score)), contacted.Count(r => b.In(r.Score) && r.Stage >= 2))).ToList();
        return Ok(new FunnelDto(Row("all", "All businesses", rows), byGroup, byScore));
    }

    // ---------- helpers ----------

    private sealed record FunnelItem(Guid? GroupId, string? GroupName, int? Score, bool DoNotContact, int Stage);

    private async Task<MeetingPrepDraft> PrepAsync(Prospect p, string lang)
    {
        var log = await db.ProspectContacts.AsNoTracking().Where(c => c.ProspectId == p.Id).ToListAsync();
        var catalogue = await db.ServiceOffers.AsNoTracking().Where(o => o.IsActive).ToListAsync();
        return MeetingPrep.Build(p, log, catalogue, lang, await CurrentUserNameAsync(), DateTime.UtcNow);
    }

    private async Task AddSystemEntryAsync(Guid prospectId, ContactKind kind, string text, DateTime now, Guid? meetingId = null) =>
        ProspectLog.AddSystemEntry(db, prospectId, kind, text, now, CurrentUserId, await CurrentUserNameAsync(), meetingId);

    /// <summary>After a refusal: planned meetings cancelled, open next-step tasks closed (see ProspectLog).</summary>
    private async Task CancelOpenMeetingsAsync(Prospect p, string reason, DateTime now) =>
        await ProspectLog.CancelOpenMeetingsAsync(db, p, reason, now, CurrentUserId, await CurrentUserNameAsync());

    private static string? MeetingError(DateTime startsUtc, int? duration)
    {
        if (duration is < 5 or > 480) return "Duration: from 5 minutes to 8 hours.";
        if (startsUtc < DateTime.UtcNow.AddYears(-1) || startsUtc > DateTime.UtcNow.AddYears(2)) return "Check the meeting date.";
        return null;
    }

    /// <summary>"Thu 10 Dec 10:00", Israel time.</summary>
    private static string When(DateTime utc) => IsraelTime.ToLocal(utc).ToString("ddd d MMM HH:mm", CultureInfo.InvariantCulture);

    private static string Place(ProspectMeeting m) => m.Location is null ? "" : $" — {m.Location}";

    private static string? Clean(string? s, int max)
    {
        var t = s?.Trim();
        return string.IsNullOrEmpty(t) ? null : t.Length <= max ? t : t[..max];
    }

    private static ContactDto ToDto(ProspectContact c) => new(
        c.Id, c.Kind, c.Outcome, c.OccurredAt, c.Text, c.Automatic, c.MeetingId, c.CreatedByName, c.CreatedAt, c.EditedByName, c.EditedAt);

    private static MeetingDto ToDto(ProspectMeeting m) => new(
        m.Id, m.ProspectId, m.Prospect?.Name ?? "", m.State, m.StartsAt, m.FirstStartsAt, m.RescheduleCount, m.DurationMinutes,
        m.Location, m.Participants, m.Language, m.Goal, m.Facts, m.Assumptions, m.Intro, m.Questions, m.Offers,
        m.Summary, m.Agreements, m.OpenQuestions, m.Impressions, m.NextStep, m.NextStepAt, m.NextStepTaskId, m.HeldAt,
        m.CreatedAt, m.UpdatedAt);
}
