using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;
using SmartCRM.Core.Interfaces;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Controllers;

public record ProspectDto(
    Guid Id, string Name, Guid? GroupId, string? GroupName, string? City, string? Address, string? Phone, string? Website, string? Email,
    string? SocialUrl, string? ContactPerson, string Language, string? Source, ProspectStatus Status, string? Notes,
    DateTime? AuditedAt, bool? SiteReachable, bool? Https, bool? MobileFriendly, bool? HasBooking, bool? HasContactForm,
    bool? HasWhatsApp, int? CopyrightYear, string? AuditError, IReadOnlyList<ProspectFinding> Findings,
    int ContactCount, DateTime? LastContactAt, DateTime? NextContactAt, Guid? LeadId, DateTime CreatedAt, DateTime UpdatedAt,
    int? Score, WebsiteState WebsiteState, DateTime? WebsiteSearchedAt, string? WebsiteSearchNote,
    int? ScoreNeed, int? ScoreValue, int? ScoreReach, decimal? Rating, int? ReviewCount,
    bool DoNotContact, string? DoNotContactReason, DateTime? DoNotContactAt,
    DateTime? NextMeetingAt, ContactOutcome? LastOutcome, string? PlaceId, string? Country, string? Problem, string? Offer,
    int DraftCount = 0, int TraitsChecked = 0, int TraitsTotal = 0, ProspectPointsDto? Points = null);

/// <summary>The score of a business whose characteristics give points: the need they add up to (null = none checked yet),
/// and the two other parts, as set by hand or worked out from the card.</summary>
public record ProspectPointsDto(int? Need, int Value, int Reach, int Earned, int Possible, int Checked, int Total);

/// <param name="NoWebsite">With an empty Website: true = looked for a site and found none, false = not looked yet,
/// null = keep what is known (a new business: not looked yet).</param>
/// <param name="NoWebsiteSource">Where the site was looked for (defaults to Source).</param>
/// <param name="AllowDuplicate">Save even though it looks like a business already in the list (possible duplicates only).</param>
/// <param name="PlaceId">Google place ID, when added from a Google search. Only on create; linking later is POST api/places/link.</param>
/// <param name="Problem">The visible problem that makes it a candidate.</param>
/// <param name="Offer">What to offer it (empty = the group's offer).</param>
public record SaveProspectRequest(
    string Name, Guid? GroupId, string? City, string? Address, string? Phone, string? Website, string? Email,
    string? SocialUrl, string? ContactPerson, string? Language, string? Source, string? Notes,
    ProspectStatus? Status, DateTime? NextContactAt, int? Score = null,
    bool? NoWebsite = null, string? NoWebsiteSource = null, bool AllowDuplicate = false,
    int? ScoreNeed = null, int? ScoreValue = null, int? ScoreReach = null, decimal? Rating = null, int? ReviewCount = null,
    string? PlaceId = null, string? Country = null, string? Problem = null, string? Offer = null);

/// <summary>"I contacted them": by default a message with no answer yet.</summary>
public record ContactedRequest(ContactKind? Kind = null, ContactOutcome? Outcome = null, string? Text = null);

/// <summary>Businesses from a research list (CSV in the browser). Duplicates and invalid rows are skipped, not fatal.</summary>
public record ImportProspectsRequest(List<SaveProspectRequest> Items);
/// <param name="Index">Position of the row in the request's Items.</param>
public record ImportSkipDto(string Name, string Reason, int Index);
public record ImportProspectsResult(int Created, int Audited, List<ImportSkipDto> Skipped);

public enum ImportVerdict { New, Duplicate, PossibleDuplicate, Invalid }
/// <summary>What importing this row would do, before anything is saved.</summary>
public record ImportCheckDto(int Index, ImportVerdict Verdict, string? Reason, Guid? ExistingId);

public record ProspectMessageRequest(string? Language, string? Kind);
public record ProspectMessageDto(string Language, string Kind, string Text);
/// <summary>ByGroup: business count per group id ("none" = without a group). Unscored: businesses without a score yet.</summary>
public record ProspectStatsDto(Dictionary<ProspectStatus, int> ByStatus, Dictionary<string, int> ByGroup, int FollowUpsDue, int Total, int Unscored,
    int DoNotContact, int OpenMeetings);

/// <summary>
/// Outreach to local businesses: add a business by hand, check its website, draft a personal message,
/// note each contact and the next follow-up, turn it into a client when it answers.
/// Nothing is sent from here: the user sends every message himself.
/// </summary>
[ApiController]
[Route("api/prospects")]
[Authorize]
public class ProspectsController(AppDbContext db, SiteAuditor auditor, IActivityLogRepository activity) : ControllerBase
{
    /// <summary>Days until the next contact after a message without an answer.</summary>
    public const int FollowUpDays = OutreachRules.FollowUpDays;
    /// <summary>Longest problem or offer text of a business.</summary>
    public const int MaxProblem = 1000;

    private string CurrentUserId =>
        User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)
        ?? throw new UnauthorizedAccessException();

    /// <summary>Businesses, follow-ups that are due first, then by score (not scored last).
    /// due=true: only those due now; unscored=true: only those without a score; meetings=true: with a planned meeting;
    /// doNotContact=true: only those who asked not to be contacted.</summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<ProspectDto>>> GetAll(
        [FromQuery] ProspectStatus? status, [FromQuery] Guid? groupId, [FromQuery] bool noGroup = false, [FromQuery] bool due = false,
        [FromQuery] string? q = null, [FromQuery] bool unscored = false, [FromQuery] bool meetings = false, [FromQuery] bool doNotContact = false,
        [FromQuery] Guid? traitId = null, [FromQuery] string? traitValue = null)
    {
        var now = DateTime.UtcNow;
        var query = db.Prospects.AsNoTracking().Include(p => p.Group).AsQueryable();
        if (status is not null) query = query.Where(p => p.Status == status);
        if (unscored) query = query.Where(p => p.Score == null);
        if (groupId is not null) query = query.Where(p => p.GroupId == groupId);
        else if (noGroup) query = query.Where(p => p.GroupId == null);
        if (due) query = query.Where(p => p.NextContactAt != null && p.NextContactAt <= now && !p.DoNotContact
                                          && p.Status != ProspectStatus.Won && p.Status != ProspectStatus.Lost);
        if (meetings) query = query.Where(p => p.Meetings.Any(m => m.State == MeetingState.Scheduled));
        if (doNotContact) query = query.Where(p => p.DoNotContact);
        if (traitId is not null)
        {
            // Who has a characteristic, who does not, who is not checked yet
            var trait = await db.ProspectTraits.AsNoTracking().FirstOrDefaultAsync(t => t.Id == traitId);
            if (trait is null) return BadRequest(new { message = "No such characteristic." });
            try { query = ProspectTraitRules.Filter(query, [trait], string.IsNullOrWhiteSpace(traitValue) ? ProspectTraitRules.Checked : traitValue); }
            catch (ArgumentException e) { return BadRequest(new { message = e.Message }); }
        }
        if (!string.IsNullOrWhiteSpace(q))
        {
            var like = $"%{q.Trim()}%";
            query = query.Where(p => EF.Functions.ILike(p.Name, like) || (p.City != null && EF.Functions.ILike(p.City, like))
                                     || (p.Phone != null && EF.Functions.ILike(p.Phone, like)));
        }
        var list = await query
            .OrderBy(p => p.NextContactAt == null || p.NextContactAt > now ? 1 : 0)
            .ThenBy(p => p.NextContactAt)
            .ThenByDescending(p => p.Score ?? -1)
            .ThenByDescending(p => p.UpdatedAt)
            .Take(500).ToListAsync();
        var extras = await ExtrasAsync(list.Select(p => p.Id).ToList());
        return Ok(list.Select(p => ToDto(p, now, extras.GetValueOrDefault(p.Id))));
    }

    [HttpGet("stats")]
    public async Task<ActionResult<ProspectStatsDto>> Stats()
    {
        var now = DateTime.UtcNow;
        var rows = await db.Prospects.AsNoTracking().Select(p => new { p.Status, p.GroupId, p.NextContactAt, p.Score, p.DoNotContact }).ToListAsync();
        return Ok(new ProspectStatsDto(
            Enum.GetValues<ProspectStatus>().ToDictionary(s => s, s => rows.Count(r => r.Status == s)),
            rows.GroupBy(r => r.GroupId?.ToString() ?? "none").ToDictionary(g => g.Key, g => g.Count()),
            rows.Count(r => r.NextContactAt <= now && !r.DoNotContact && r.Status is not (ProspectStatus.Won or ProspectStatus.Lost)),
            rows.Count,
            rows.Count(r => r.Score == null),
            rows.Count(r => r.DoNotContact),
            await db.ProspectMeetings.CountAsync(m => m.State == MeetingState.Scheduled)));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ProspectDto>> Get(Guid id)
    {
        var p = await db.Prospects.AsNoTracking().Include(x => x.Group).FirstOrDefaultAsync(x => x.Id == id);
        return p is null ? NotFound() : Ok(await DtoAsync(p));
    }

    /// <summary>The business a client card was made from, so its log and meetings can be shown on the client and its orders.</summary>
    [HttpGet("by-lead/{leadId:guid}")]
    public async Task<ActionResult<ProspectDto>> ByLead(Guid leadId)
    {
        var p = await db.Prospects.AsNoTracking().Include(x => x.Group).FirstOrDefaultAsync(x => x.LeadId == leadId);
        return p is null ? NotFound() : Ok(await DtoAsync(p));
    }

    /// <summary>
    /// Adds a business. Its website, if any, is checked right away. The same business twice is refused (409);
    /// one that only looks like a business in the list is refused with possible=true, unless AllowDuplicate says to save it anyway.
    /// </summary>
    [HttpPost]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProspectDto>> Create([FromBody] SaveProspectRequest r, CancellationToken ct)
    {
        if (Validate(r) is { } error) return BadRequest(new { message = error });
        if (await GroupErrorAsync(r.GroupId) is { } groupError) return BadRequest(new { message = groupError });
        var placeId = string.IsNullOrWhiteSpace(r.PlaceId) ? null : r.PlaceId.Trim();
        if (placeId is not null && !PlacesController.IsPlaceId(placeId)) return BadRequest(new { message = "That is not a Google place ID." });
        if (await PlaceConflictAsync(placeId, ct) is { } placeTaken) return placeTaken;
        if (DuplicateConflict(r, await ExistingKeysAsync(ct), null) is { } conflict) return conflict;

        var p = new Prospect();
        Apply(p, r);
        if (placeId is not null)
        {
            p.PlaceId = placeId;
            p.PlaceLinkedAt = DateTime.UtcNow;
        }
        if (!string.IsNullOrWhiteSpace(p.Website)) await AuditAsync(p, ct); // slow: done before taking the lock

        await using (var tx = await LockProspectsAsync(ct))
        {
            // Someone may have added the same business while the site was being checked.
            if (await PlaceConflictAsync(placeId, ct) is { } placeLate) return placeLate;
            if (DuplicateConflict(r, await ExistingKeysAsync(ct), null) is { } late) return late;
            db.Prospects.Add(p);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        await db.Entry(p).Reference(x => x.Group).LoadAsync(ct);
        return CreatedAtAction(nameof(Get), new { id = p.Id }, await DtoAsync(p));
    }

    /// <summary>Rows per import request; the browser sends a longer file in parts.</summary>
    public const int MaxImport = 100;
    /// <summary>Rows per check request: nothing is saved or fetched, so a whole file fits.</summary>
    public const int MaxCheck = 1000;

    /// <summary>
    /// What importing these rows would do, saving nothing: new, a duplicate of a business already in the list
    /// (or of an earlier row), a possible duplicate the user should look at, or invalid. Used for the preview.
    /// </summary>
    [HttpPost("import/check")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<List<ImportCheckDto>>> CheckImport([FromBody] ImportProspectsRequest r, CancellationToken ct)
    {
        var items = r.Items ?? [];
        if (items.Count > MaxCheck) return BadRequest(new { message = $"At most {MaxCheck} businesses at a time." });
        var groups = await db.ProspectGroups.AsNoTracking().ToDictionaryAsync(g => g.Id, ct);
        var verdicts = Classify(items, await ExistingKeysAsync(ct), groups, await DoNotContactIdsAsync(ct));
        return Ok(verdicts.Select((v, i) => new ImportCheckDto(i, v.Verdict, v.Reason, v.ExistingId)).ToList());
    }

    /// <summary>
    /// Adds many businesses at once (a research list). Duplicates, possible duplicates (unless AllowDuplicate) and
    /// invalid rows are skipped with the reason and the row index. Sites are checked a few at a time.
    /// Two imports at once cannot both add the same business: the final check and the insert run under a lock.
    /// </summary>
    [HttpPost("import")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ImportProspectsResult>> Import([FromBody] ImportProspectsRequest r, CancellationToken ct)
    {
        var items = r.Items ?? [];
        if (items.Count == 0) return BadRequest(new { message = "Nothing to import." });
        if (items.Count > MaxImport) return BadRequest(new { message = $"At most {MaxImport} businesses at a time." });
        var groups = await db.ProspectGroups.AsNoTracking().ToDictionaryAsync(g => g.Id, ct);

        // Site checks are slow, so they run first, without the lock, for the rows that will most likely be added.
        var first = Classify(items, await ExistingKeysAsync(ct), groups, []);
        var toCheck = Enumerable.Range(0, items.Count)
            .Where(i => first[i].Verdict == ImportVerdict.New && Clean(items[i].Website, 500) is not null).ToList();
        using var gate = new SemaphoreSlim(5);
        var audits = (await Task.WhenAll(toCheck.Select(async i =>
        {
            await gate.WaitAsync(ct);
            try { return (i, result: await RunAuditAsync(Clean(items[i].Website, 500)!, ct)); }
            finally { gate.Release(); }
        }))).ToDictionary(x => x.i, x => x.result);

        await using var tx = await LockProspectsAsync(ct);
        // Again under the lock: another import may have added some of these businesses meanwhile.
        var final = Classify(items, await ExistingKeysAsync(ct), groups, await DoNotContactIdsAsync(ct));
        var skipped = new List<ImportSkipDto>();
        var added = new List<Prospect>();
        var audited = 0;
        for (var i = 0; i < items.Count; i++)
        {
            if (final[i].Verdict != ImportVerdict.New) { skipped.Add(new(NameOf(items[i]), final[i].Reason ?? "Skipped.", i)); continue; }
            var p = new Prospect();
            Apply(p, items[i]);
            if (p.Website is not null)
            {
                ApplyAudit(p, audits.TryGetValue(i, out var a) ? a : await RunAuditAsync(p.Website, ct));
                audited++;
            }
            added.Add(p);
        }
        db.Prospects.AddRange(added);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Ok(new ImportProspectsResult(added.Count, audited, skipped));
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProspectDto>> Update(Guid id, [FromBody] SaveProspectRequest r, CancellationToken ct)
    {
        var p = await db.Prospects.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null) return NotFound();
        if (Validate(r) is { } error) return BadRequest(new { message = error });
        if (r.GroupId != p.GroupId && await GroupErrorAsync(r.GroupId) is { } groupError) return BadRequest(new { message = groupError });
        // Only an edit of the name, phone, site or address can make a new duplicate. Otherwise a branch the user
        // already confirmed as a separate business would be questioned again on every edit of its notes.
        var identityChanged = !ProspectMatcher.SameIdentity(KeyOf(r, id), ProspectMatcher.Key(p.Id, p.Name, p.Phone, p.Website, p.Address, p.City));
        if (identityChanged && DuplicateConflict(r, await ExistingKeysAsync(ct), id) is { } conflict) return conflict;

        var siteChanged = !string.Equals(Clean(r.Website, 500), p.Website, StringComparison.OrdinalIgnoreCase);
        Apply(p, r);
        if (siteChanged)
        {
            if (p.Website is null) ClearAudit(p); // the old check was about a site that is no longer listed
            else await AuditAsync(p, ct);
        }
        await db.SaveChangesAsync(ct);
        await ProspectPoints.RecalcAsync(db, [p.Id], ct); // another group, phone or reviews
        await db.Entry(p).Reference(x => x.Group).LoadAsync(ct);
        return Ok(await DtoAsync(p));
    }

    /// <summary>Checks the website again.</summary>
    [HttpPost("{id:guid}/audit")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProspectDto>> Audit(Guid id, CancellationToken ct)
    {
        var p = await db.Prospects.Include(x => x.Group).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null) return NotFound();
        if (string.IsNullOrWhiteSpace(p.Website)) return BadRequest(new { message = "Add the business's website first." });
        await AuditAsync(p, ct);
        await db.SaveChangesAsync(ct);
        return Ok(await DtoAsync(p));
    }

    /// <summary>A draft message for this business, signed with the current user's name. Not sent.</summary>
    [HttpPost("{id:guid}/message")]
    public async Task<ActionResult<ProspectMessageDto>> Message(Guid id, [FromBody] ProspectMessageRequest r)
    {
        var p = await db.Prospects.AsNoTracking().Include(x => x.Group).FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();
        if (p.DoNotContact) return Conflict(new { message = OutreachRules.DoNotContactMessage });
        var lang = ProspectMessages.Languages.Contains(r.Language) ? r.Language! : p.Language;
        var kind = r.Kind == "followup" ? "followup" : "first";
        var sender = (await db.Users.AsNoTracking().Where(u => u.Id == CurrentUserId).Select(u => u.FullName).FirstOrDefaultAsync()) ?? "";
        return Ok(new ProspectMessageDto(lang, kind, ProspectMessages.Build(p, lang, kind, sender.Trim(), DateTime.UtcNow)));
    }

    /// <summary>
    /// Notes that a message was sent or a call made (written to the log): the next follow-up is planned in a few days.
    /// Without a body: a message with no answer yet.
    /// </summary>
    [HttpPost("{id:guid}/contacted")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProspectDto>> Contacted(Guid id, [FromBody] ContactedRequest? r = null)
    {
        var p = await db.Prospects.Include(x => x.Group).FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();
        if (p.DoNotContact) return Conflict(new { message = OutreachRules.DoNotContactMessage });
        var kind = r?.Kind ?? ContactKind.Message;
        var outcome = r?.Outcome ?? ContactOutcome.None;
        if (!OutreachRules.ReachesThem(kind)) return BadRequest(new { message = "A message, a call or a visit." });
        if (!Enum.IsDefined(outcome)) return BadRequest(new { message = "Unknown outcome." });
        // A refusal goes through the business's log, which also cancels meetings and closes their tasks.
        if (outcome == ContactOutcome.Refused)
            return BadRequest(new { message = "Write a refusal in the business's log (or mark “do not contact”)." });
        var now = DateTime.UtcNow;
        db.ProspectContacts.Add(new ProspectContact
        {
            ProspectId = p.Id, Kind = kind, Outcome = outcome, OccurredAt = now, Text = Clean(r?.Text, 2000) ?? "",
            CreatedById = CurrentUserId,
            CreatedByName = (await db.Users.AsNoTracking().Where(u => u.Id == CurrentUserId).Select(u => u.FullName).FirstOrDefaultAsync())?.Trim() ?? "",
        });
        OutreachRules.ApplyContact(p, kind, outcome, now);
        await db.SaveChangesAsync();
        return Ok(await DtoAsync(p));
    }

    /// <summary>Makes a client card from the business (once) and links it.</summary>
    [HttpPost("{id:guid}/client")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProspectDto>> MakeClient(Guid id)
    {
        var p = await db.Prospects.Include(x => x.Group).FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();
        if (p.LeadId is { } existing && await db.Leads.AnyAsync(l => l.Id == existing)) return Ok(await DtoAsync(p));

        var lead = NewClient(p, CurrentUserId);
        db.Leads.Add(lead);
        p.LeadId = lead.Id;
        p.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await activity.LogAsync("Created client from outreach", EntityType.Lead, lead.Id, lead.Company ?? lead.Name, CurrentUserId);
        return Ok(await DtoAsync(p));
    }

    /// <summary>The client card made from a business (also used by the MCP tool convert_to_client).</summary>
    internal static Lead NewClient(Prospect p, string userId)
    {
        var notes = string.Join('\n', new[]
        {
            $"From outreach ({p.Group?.Name ?? "no group"}{(p.City is null ? "" : ", " + p.City)})",
            p.Website is null ? null : "Site: " + p.Website,
            p.Address is null ? null : "Address: " + p.Address,
            p.Notes,
        }.Where(x => !string.IsNullOrWhiteSpace(x)));
        return new Lead
        {
            Name = Clean(p.ContactPerson, 200) ?? p.Name,
            Company = p.Name,
            Email = p.Email ?? "",
            Phone = p.Phone,
            Source = p.Source is null ? "Outreach" : $"Outreach · {p.Source}",
            Notes = notes.Length > 2000 ? notes[..2000] : notes,
            Status = p.Status >= ProspectStatus.Replied ? LeadStatus.Qualified : LeadStatus.Contacted,
            AssignedToId = userId,
        };
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var deleted = await db.Prospects.Where(x => x.Id == id).ExecuteDeleteAsync();
        return deleted == 0 ? NotFound() : NoContent();
    }

    private async Task AuditAsync(Prospect p, CancellationToken ct) => ApplyAudit(p, await RunAuditAsync(p.Website!, ct));

    private async Task<SiteAuditResult> RunAuditAsync(string website, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));
        return await auditor.AuditAsync(website, timeout.Token);
    }

    /// <summary>Writes what the website check found into the card (also used by the MCP tool check_website).</summary>
    internal static void ApplyAudit(Prospect p, SiteAuditResult a)
    {
        p.AuditedAt = DateTime.UtcNow;
        p.SiteReachable = a.Reachable;
        p.Https = a.Https;
        p.MobileFriendly = a.MobileFriendly;
        p.HasBooking = a.HasBooking;
        p.HasContactForm = a.HasContactForm;
        p.HasWhatsApp = a.HasWhatsApp;
        p.CopyrightYear = a.CopyrightYear;
        p.AuditError = a.Error is null ? null : a.Error.Length > 300 ? a.Error[..300] : a.Error;
        if (p.Status == ProspectStatus.Found) p.Status = ProspectStatus.Researched;
    }

    /// <summary>A business can only be put into an existing, active group.</summary>
    private async Task<string?> GroupErrorAsync(Guid? groupId)
    {
        if (groupId is null) return null;
        var g = await db.ProspectGroups.AsNoTracking().FirstOrDefaultAsync(x => x.Id == groupId);
        return g is null ? "That group does not exist." : g.IsActive ? null : $"The group \"{g.Name}\" is archived.";
    }

    /// <summary>Every business reduced to what duplicates are compared by.</summary>
    private async Task<List<ProspectKey>> ExistingKeysAsync(CancellationToken ct) =>
        (await db.Prospects.AsNoTracking().Select(p => new { p.Id, p.Name, p.Phone, p.Website, p.Address, p.City }).ToListAsync(ct))
        .Select(p => ProspectMatcher.Key(p.Id, p.Name, p.Phone, p.Website, p.Address, p.City)).ToList();

    /// <summary>409 when this Google place is already a business in the list (whatever its name there).</summary>
    private async Task<ObjectResult?> PlaceConflictAsync(string? placeId, CancellationToken ct)
    {
        if (placeId is null) return null;
        var other = await db.Prospects.AsNoTracking().Where(p => p.PlaceId == placeId)
            .Select(p => new { p.Id, p.Name, p.DoNotContact }).FirstOrDefaultAsync(ct);
        if (other is null) return null;
        return Conflict(new
        {
            message = other.DoNotContact ? $"Already in the list as “{other.Name}”, who asked not to be contacted." : $"Already in the list as “{other.Name}”.",
            id = other.Id,
            possible = false,
        });
    }

    private async Task<HashSet<Guid>> DoNotContactIdsAsync(CancellationToken ct) =>
        (await db.Prospects.AsNoTracking().Where(p => p.DoNotContact).Select(p => p.Id).ToListAsync(ct)).ToHashSet();

    internal static ProspectKey KeyOf(SaveProspectRequest r, Guid id) =>
        ProspectMatcher.Key(id, r.Name ?? "", r.Phone, r.Website, r.Address, r.City);

    /// <summary>409 for the same business, or for a possible duplicate the user has not confirmed (possible = true).</summary>
    private ObjectResult? DuplicateConflict(SaveProspectRequest r, List<ProspectKey> existing, Guid? self)
    {
        var match = ProspectMatcher.Find(KeyOf(r, self ?? Guid.NewGuid()), existing);
        if (match is null || (match.Kind == DuplicateKind.Possible && r.AllowDuplicate)) return null;
        return Conflict(new { message = match.Reason, id = match.Id, possible = match.Kind == DuplicateKind.Possible });
    }

    private sealed record RowVerdict(ImportVerdict Verdict, string? Reason, Guid? ExistingId);

    /// <summary>What importing each row would do, compared with the list and with the rows before it in the same file.</summary>
    private static List<RowVerdict> Classify(
        List<SaveProspectRequest> items, List<ProspectKey> existing, Dictionary<Guid, ProspectGroup> groups, HashSet<Guid> doNotContact)
    {
        // Rows of the file itself get an empty id: a match with one of them points at no saved business.
        var known = new List<ProspectKey>(existing);
        var verdicts = new List<RowVerdict>(items.Count);
        foreach (var item in items)
        {
            if (item is null) { verdicts.Add(new(ImportVerdict.Invalid, "Empty row.", null)); continue; }
            if (Validate(item) is { } error) { verdicts.Add(new(ImportVerdict.Invalid, error, null)); continue; }
            if (item.GroupId is { } gid && (!groups.TryGetValue(gid, out var g) || !g.IsActive))
            { verdicts.Add(new(ImportVerdict.Invalid, "Group not found or archived.", null)); continue; }

            var key = KeyOf(item, Guid.NewGuid());
            var match = ProspectMatcher.Find(key, known);
            var inFile = match?.Id == Guid.Empty;
            Guid? existingId = match is null || inFile ? null : match.Id;
            // Someone who asked not to be contacted never comes back as a new business, even as a "possible" one.
            if (existingId is { } refusedId && doNotContact.Contains(refusedId))
            {
                verdicts.Add(new(ImportVerdict.Duplicate, $"Asked not to be contacted: {match!.Name} ({match.Reason})", existingId));
                continue;
            }
            if (match?.Kind == DuplicateKind.Exact)
            {
                verdicts.Add(new(ImportVerdict.Duplicate, inFile ? $"Twice in the file: {match.Name}" : match.Reason, existingId));
                continue;
            }
            if (match is not null && !item.AllowDuplicate)
            {
                verdicts.Add(new(ImportVerdict.PossibleDuplicate, match.Reason + (inFile ? " (earlier in the file)" : ""), existingId));
                continue;
            }
            verdicts.Add(new(ImportVerdict.New, match?.Reason, existingId));
            known.Add(key with { Id = Guid.Empty });
        }
        return verdicts;
    }

    private static string NameOf(SaveProspectRequest? r) => string.IsNullOrWhiteSpace(r?.Name) ? "(no name)" : r.Name.Trim();

    /// <summary>
    /// One writer at a time when businesses are added, so two imports of the same file at once cannot both add it.
    /// A Postgres advisory lock that lives as long as the transaction (released on commit or rollback).
    /// </summary>
    private Task<IDbContextTransaction> LockProspectsAsync(CancellationToken ct) => LockProspectsAsync(db, ct);

    internal static async Task<IDbContextTransaction> LockProspectsAsync(AppDbContext db, CancellationToken ct)
    {
        var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7340021)", ct);
        return tx;
    }

    internal static void ClearAudit(Prospect p)
    {
        p.AuditedAt = null;
        p.SiteReachable = p.Https = p.MobileFriendly = p.HasBooking = p.HasContactForm = p.HasWhatsApp = null;
        p.CopyrightYear = null;
        p.AuditError = null;
    }

    internal static string? Validate(SaveProspectRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Name)) return "Enter the business name.";
        if (!string.IsNullOrWhiteSpace(r.Website) && !SiteAuditor.TryNormalize(r.Website, out _)) return "The website should look like example.co.il.";
        if (!string.IsNullOrWhiteSpace(r.Email) && !r.Email.Contains('@')) return "The email address does not look right.";
        if (r.Language is { Length: > 0 } l && !ProspectMessages.Languages.Contains(l)) return "Language must be he, ru or en.";
        if (r.Score is < 0 or > 100 || r.ScoreNeed is < 0 or > 100 || r.ScoreValue is < 0 or > 100 || r.ScoreReach is < 0 or > 100)
            return "Scores must be between 0 and 100.";
        if (r.Rating is < 0 or > 5) return "The rating must be between 0 and 5.";
        if (r.ReviewCount is < 0) return "The number of reviews cannot be negative.";
        if (r.Problem is { Length: > MaxProblem } || r.Offer is { Length: > MaxProblem }) return $"The problem and the offer can be up to {MaxProblem} characters each.";
        return null;
    }

    internal static void Apply(Prospect p, SaveProspectRequest r)
    {
        p.Name = Clean(r.Name, 200)!;
        p.GroupId = r.GroupId;
        p.Country = Clean(r.Country, 100);
        p.City = Clean(r.City, 100);
        p.Address = Clean(r.Address, 300);
        p.Phone = Clean(r.Phone, 50);
        p.Website = Clean(r.Website, 500);
        p.Email = Clean(r.Email, 200);
        p.SocialUrl = Clean(r.SocialUrl, 500);
        p.ContactPerson = Clean(r.ContactPerson, 150);
        p.Language = r.Language is { Length: > 0 } l ? l : p.Language;
        p.Source = Clean(r.Source, 100);
        p.Notes = Clean(r.Notes, 4000);
        p.Problem = Clean(r.Problem, MaxProblem);
        p.Offer = Clean(r.Offer, MaxProblem);
        p.ScoreNeed = r.ScoreNeed;
        p.ScoreValue = r.ScoreValue;
        p.ScoreReach = r.ScoreReach;
        // All three parts given: the total follows them, so the number and its reasons never disagree.
        // While characteristics give points the system counts the score (ProspectPoints.RecalcAsync): the number sent back is the
        // counted one, so it must not replace the one set by hand.
        var parts = ProspectScorer.Total(r.ScoreNeed, r.ScoreValue, r.ScoreReach);
        if (p.PointsNeed is null) p.Score = p.ScoreByHand = parts ?? r.Score;
        else if (parts is not null) p.ScoreByHand = parts;
        p.Rating = r.Rating is { } rating ? Math.Round(rating, 1) : null;
        p.ReviewCount = r.ReviewCount;
        if (r.Status is { } s) p.Status = s;
        p.NextContactAt = r.NextContactAt is { } next ? DateTime.SpecifyKind(next, DateTimeKind.Utc) : null;
        p.UpdatedAt = DateTime.UtcNow;
        ApplyWebsiteState(p, r);
    }

    /// <summary>A filled-in address means Listed. Without one: NotFound only when the user says the site was looked for.</summary>
    private static void ApplyWebsiteState(Prospect p, SaveProspectRequest r)
    {
        if (p.Website is not null)
        {
            p.WebsiteState = WebsiteState.Listed;
            p.WebsiteSearchedAt = null;
            p.WebsiteSearchNote = null;
        }
        else if (r.NoWebsite == true)
        {
            if (p.WebsiteState != WebsiteState.NotFound) p.WebsiteSearchedAt = DateTime.UtcNow;
            p.WebsiteState = WebsiteState.NotFound;
            p.WebsiteSearchNote = Clean(r.NoWebsiteSource, 100) ?? p.WebsiteSearchNote ?? p.Source;
        }
        else if (r.NoWebsite == false || p.WebsiteState == WebsiteState.Listed)
        {
            p.WebsiteState = WebsiteState.Unknown;
            p.WebsiteSearchedAt = null;
            p.WebsiteSearchNote = null;
        }
    }

    internal static string? Clean(string? s, int max)
    {
        var t = s?.Trim();
        return string.IsNullOrEmpty(t) ? null : t.Length <= max ? t : t[..max];
    }

    /// <summary>What the card shows from the log and the meetings: the next planned meeting and the latest answer.</summary>
    private sealed record Extras(DateTime? NextMeetingAt, ContactOutcome? LastOutcome, int DraftCount, int TraitsChecked, int TraitsTotal, PointsResult? Points);

    private async Task<Dictionary<Guid, Extras>> ExtrasAsync(List<Guid> ids)
    {
        if (ids.Count == 0) return [];
        var meetings = await db.ProspectMeetings.AsNoTracking()
            .Where(m => ids.Contains(m.ProspectId) && m.State == MeetingState.Scheduled)
            .GroupBy(m => m.ProspectId).Select(g => new { g.Key, At = g.Min(m => m.StartsAt) })
            .ToDictionaryAsync(x => x.Key, x => x.At);
        var outcomes = (await db.ProspectContacts.AsNoTracking()
                .Where(c => ids.Contains(c.ProspectId) && c.Outcome != ContactOutcome.None)
                .Select(c => new { c.ProspectId, c.Outcome, c.OccurredAt }).ToListAsync())
            .GroupBy(c => c.ProspectId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(c => c.OccurredAt).First().Outcome);
        var drafts = await db.ProspectDrafts.AsNoTracking().Where(d => ids.Contains(d.ProspectId))
            .GroupBy(d => d.ProspectId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count);
        var points = await ProspectPoints.ForAsync(db, ids);
        // How many of its characteristics each business is checked for
        var traits = await db.ProspectTraits.AsNoTracking().Select(t => new { t.Id, t.GroupId, t.ProspectId }).ToListAsync();
        var groupOf = await db.Prospects.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.GroupId);
        var values = (await db.ProspectTraitValues.AsNoTracking().Where(v => ids.Contains(v.ProspectId)).Select(v => new { v.ProspectId, v.TraitId }).ToListAsync())
            .ToLookup(v => v.ProspectId, v => v.TraitId);
        return ids.Distinct().ToDictionary(id => id, id =>
        {
            var group = groupOf.GetValueOrDefault(id);
            var mine = traits.Where(t => t.ProspectId == id || (t.ProspectId == null && (t.GroupId == null || t.GroupId == group))).Select(t => t.Id).ToHashSet();
            return new Extras(
                meetings.TryGetValue(id, out var at) ? at : null,
                outcomes.TryGetValue(id, out var o) ? o : null,
                drafts.GetValueOrDefault(id),
                values[id].Count(mine.Contains), mine.Count, points.GetValueOrDefault(id));
        });
    }

    private async Task<ProspectDto> DtoAsync(Prospect p) =>
        ToDto(p, DateTime.UtcNow, (await ExtrasAsync([p.Id])).GetValueOrDefault(p.Id));

    private static ProspectDto ToDto(Prospect p, DateTime now, Extras? x) => new(
        p.Id, p.Name, p.GroupId, p.Group?.Name, p.City, p.Address, p.Phone, p.Website, p.Email, p.SocialUrl, p.ContactPerson, p.Language,
        p.Source, p.Status, p.Notes, p.AuditedAt, p.SiteReachable, p.Https, p.MobileFriendly, p.HasBooking, p.HasContactForm,
        p.HasWhatsApp, p.CopyrightYear, p.AuditError, ProspectMessages.Findings(p, now),
        p.ContactCount, p.LastContactAt, p.NextContactAt, p.LeadId, p.CreatedAt, p.UpdatedAt, p.Score,
        p.WebsiteState, p.WebsiteSearchedAt, p.WebsiteSearchNote,
        p.ScoreNeed, p.ScoreValue, p.ScoreReach, p.Rating, p.ReviewCount,
        p.DoNotContact, p.DoNotContactReason, p.DoNotContactAt,
        x?.NextMeetingAt, x?.LastOutcome, p.PlaceId, p.Country, p.Problem, p.Offer, x?.DraftCount ?? 0,
        x?.TraitsChecked ?? 0, x?.TraitsTotal ?? 0,
        x?.Points is { } n ? new(n.Need, ProspectScorer.ValueOf(p), ProspectScorer.ReachOf(p), n.Earned, n.Possible, n.Checked, n.Total) : null);
}
