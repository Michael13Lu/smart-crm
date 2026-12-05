using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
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
    int? Score);

public record SaveProspectRequest(
    string Name, Guid? GroupId, string? City, string? Address, string? Phone, string? Website, string? Email,
    string? SocialUrl, string? ContactPerson, string? Language, string? Source, string? Notes,
    ProspectStatus? Status, DateTime? NextContactAt, int? Score = null);

/// <summary>Businesses from a research list (CSV in the browser). Duplicates and invalid rows are skipped, not fatal.</summary>
public record ImportProspectsRequest(List<SaveProspectRequest> Items);
public record ImportSkipDto(string Name, string Reason);
public record ImportProspectsResult(int Created, int Audited, List<ImportSkipDto> Skipped);

public record ProspectMessageRequest(string? Language, string? Kind);
public record ProspectMessageDto(string Language, string Kind, string Text);
/// <summary>ByGroup: business count per group id ("none" = without a group).</summary>
public record ProspectStatsDto(Dictionary<ProspectStatus, int> ByStatus, Dictionary<string, int> ByGroup, int FollowUpsDue, int Total);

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
    public const int FollowUpDays = 4;

    private string CurrentUserId =>
        User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)
        ?? throw new UnauthorizedAccessException();

    /// <summary>Businesses, follow-ups that are due first. due=true: only those due now.</summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<ProspectDto>>> GetAll(
        [FromQuery] ProspectStatus? status, [FromQuery] Guid? groupId, [FromQuery] bool noGroup = false, [FromQuery] bool due = false, [FromQuery] string? q = null)
    {
        var now = DateTime.UtcNow;
        var query = db.Prospects.AsNoTracking().Include(p => p.Group).AsQueryable();
        if (status is not null) query = query.Where(p => p.Status == status);
        if (groupId is not null) query = query.Where(p => p.GroupId == groupId);
        else if (noGroup) query = query.Where(p => p.GroupId == null);
        if (due) query = query.Where(p => p.NextContactAt != null && p.NextContactAt <= now && p.Status != ProspectStatus.Won && p.Status != ProspectStatus.Lost);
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
        return Ok(list.Select(p => ToDto(p, now)));
    }

    [HttpGet("stats")]
    public async Task<ActionResult<ProspectStatsDto>> Stats()
    {
        var now = DateTime.UtcNow;
        var rows = await db.Prospects.AsNoTracking().Select(p => new { p.Status, p.GroupId, p.NextContactAt }).ToListAsync();
        return Ok(new ProspectStatsDto(
            Enum.GetValues<ProspectStatus>().ToDictionary(s => s, s => rows.Count(r => r.Status == s)),
            rows.GroupBy(r => r.GroupId?.ToString() ?? "none").ToDictionary(g => g.Key, g => g.Count()),
            rows.Count(r => r.NextContactAt <= now && r.Status is not (ProspectStatus.Won or ProspectStatus.Lost)),
            rows.Count));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ProspectDto>> Get(Guid id)
    {
        var p = await db.Prospects.AsNoTracking().Include(x => x.Group).FirstOrDefaultAsync(x => x.Id == id);
        return p is null ? NotFound() : Ok(ToDto(p, DateTime.UtcNow));
    }

    /// <summary>Adds a business. Its website, if any, is checked right away. The same phone or site twice is refused.</summary>
    [HttpPost]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProspectDto>> Create([FromBody] SaveProspectRequest r, CancellationToken ct)
    {
        if (Validate(r) is { } error) return BadRequest(new { message = error });
        if (await GroupErrorAsync(r.GroupId) is { } groupError) return BadRequest(new { message = groupError });
        if (await FindDuplicateAsync(r.Phone, r.Website, null) is { } existing)
            return Conflict(new { message = $"This business is already in the list: {existing.Name}", id = existing.Id });

        var p = new Prospect();
        Apply(p, r);
        db.Prospects.Add(p);
        if (!string.IsNullOrWhiteSpace(p.Website)) await AuditAsync(p, ct);
        await db.SaveChangesAsync(ct);
        await db.Entry(p).Reference(x => x.Group).LoadAsync(ct);
        return CreatedAtAction(nameof(Get), new { id = p.Id }, ToDto(p, DateTime.UtcNow));
    }

    public const int MaxImport = 100;

    /// <summary>
    /// Adds many businesses at once (a research list). Rows with the same phone or site as a business already
    /// in the list, or as an earlier row, are skipped with the reason. Sites are checked a few at a time.
    /// </summary>
    [HttpPost("import")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ImportProspectsResult>> Import([FromBody] ImportProspectsRequest r, CancellationToken ct)
    {
        var items = r.Items ?? [];
        if (items.Count == 0) return BadRequest(new { message = "Nothing to import." });
        if (items.Count > MaxImport) return BadRequest(new { message = $"At most {MaxImport} businesses at a time." });

        var groups = await db.ProspectGroups.AsNoTracking().ToDictionaryAsync(g => g.Id, ct);
        var existing = await db.Prospects.AsNoTracking().Where(p => p.Phone != null || p.Website != null)
            .Select(p => new { p.Name, p.Phone, p.Website }).ToListAsync(ct);
        var phones = new Dictionary<string, string>();
        var hosts = new Dictionary<string, string>();
        foreach (var e in existing)
        {
            if (PhoneKey(e.Phone) is { } k) phones.TryAdd(k, e.Name);
            if (HostKey(e.Website) is { } h) hosts.TryAdd(h, e.Name);
        }

        var skipped = new List<ImportSkipDto>();
        var added = new List<Prospect>();
        foreach (var item in items)
        {
            var name = string.IsNullOrWhiteSpace(item.Name) ? "(no name)" : item.Name.Trim();
            if (Validate(item) is { } error) { skipped.Add(new(name, error)); continue; }
            if (item.GroupId is { } gid && (!groups.TryGetValue(gid, out var g) || !g.IsActive))
            { skipped.Add(new(name, "Group not found or archived.")); continue; }
            var phone = PhoneKey(item.Phone);
            var host = HostKey(item.Website);
            if (phone is not null && phones.TryGetValue(phone, out var samePhone)) { skipped.Add(new(name, $"Already in the list: {samePhone}")); continue; }
            if (host is not null && hosts.TryGetValue(host, out var sameSite)) { skipped.Add(new(name, $"Already in the list: {sameSite}")); continue; }

            var p = new Prospect();
            Apply(p, item);
            added.Add(p);
            if (phone is not null) phones[phone] = p.Name;
            if (host is not null) hosts[host] = p.Name;
        }

        // Site checks run in parallel (a few at a time); the database is only touched afterwards.
        var withSite = added.Where(p => !string.IsNullOrWhiteSpace(p.Website)).ToList();
        using var gate = new SemaphoreSlim(5);
        var results = await Task.WhenAll(withSite.Select(async p =>
        {
            await gate.WaitAsync(ct);
            try { return (p, await RunAuditAsync(p.Website!, ct)); }
            finally { gate.Release(); }
        }));
        foreach (var (p, a) in results) ApplyAudit(p, a);

        db.Prospects.AddRange(added);
        await db.SaveChangesAsync(ct);
        return Ok(new ImportProspectsResult(added.Count, withSite.Count, skipped));
    }

    private static string? HostKey(string? website) =>
        SiteAuditor.TryNormalize(website, out var u) ? u.Host.Replace("www.", "").ToLowerInvariant() : null;

    [HttpPut("{id:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProspectDto>> Update(Guid id, [FromBody] SaveProspectRequest r, CancellationToken ct)
    {
        var p = await db.Prospects.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null) return NotFound();
        if (Validate(r) is { } error) return BadRequest(new { message = error });
        if (r.GroupId != p.GroupId && await GroupErrorAsync(r.GroupId) is { } groupError) return BadRequest(new { message = groupError });
        if (await FindDuplicateAsync(r.Phone, r.Website, id) is { } existing)
            return Conflict(new { message = $"Another business has this phone or site: {existing.Name}", id = existing.Id });

        var siteChanged = !string.Equals(Clean(r.Website, 500), p.Website, StringComparison.OrdinalIgnoreCase);
        Apply(p, r);
        if (siteChanged) await AuditAsync(p, ct);
        await db.SaveChangesAsync(ct);
        await db.Entry(p).Reference(x => x.Group).LoadAsync(ct);
        return Ok(ToDto(p, DateTime.UtcNow));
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
        return Ok(ToDto(p, DateTime.UtcNow));
    }

    /// <summary>A draft message for this business, signed with the current user's name. Not sent.</summary>
    [HttpPost("{id:guid}/message")]
    public async Task<ActionResult<ProspectMessageDto>> Message(Guid id, [FromBody] ProspectMessageRequest r)
    {
        var p = await db.Prospects.AsNoTracking().Include(x => x.Group).FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();
        var lang = ProspectMessages.Languages.Contains(r.Language) ? r.Language! : p.Language;
        var kind = r.Kind == "followup" ? "followup" : "first";
        var sender = (await db.Users.AsNoTracking().Where(u => u.Id == CurrentUserId).Select(u => u.FullName).FirstOrDefaultAsync()) ?? "";
        return Ok(new ProspectMessageDto(lang, kind, ProspectMessages.Build(p, lang, kind, sender.Trim(), DateTime.UtcNow)));
    }

    /// <summary>Notes that a message was sent or a call made: the next follow-up is planned in a few days.</summary>
    [HttpPost("{id:guid}/contacted")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProspectDto>> Contacted(Guid id)
    {
        var p = await db.Prospects.Include(x => x.Group).FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();
        var now = DateTime.UtcNow;
        p.ContactCount++;
        p.LastContactAt = now;
        p.NextContactAt = now.AddDays(FollowUpDays);
        if (p.Status is ProspectStatus.Found or ProspectStatus.Researched) p.Status = ProspectStatus.Contacted;
        p.UpdatedAt = now;
        await db.SaveChangesAsync();
        return Ok(ToDto(p, now));
    }

    /// <summary>Makes a client card from the business (once) and links it.</summary>
    [HttpPost("{id:guid}/client")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProspectDto>> MakeClient(Guid id)
    {
        var p = await db.Prospects.Include(x => x.Group).FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();
        if (p.LeadId is { } existing && await db.Leads.AnyAsync(l => l.Id == existing)) return Ok(ToDto(p, DateTime.UtcNow));

        var notes = string.Join('\n', new[]
        {
            $"From outreach ({p.Group?.Name ?? "no group"}{(p.City is null ? "" : ", " + p.City)})",
            p.Website is null ? null : "Site: " + p.Website,
            p.Address is null ? null : "Address: " + p.Address,
            p.Notes,
        }.Where(x => !string.IsNullOrWhiteSpace(x)));
        var lead = new Lead
        {
            Name = Clean(p.ContactPerson, 200) ?? p.Name,
            Company = p.Name,
            Email = p.Email ?? "",
            Phone = p.Phone,
            Source = p.Source is null ? "Outreach" : $"Outreach · {p.Source}",
            Notes = notes.Length > 2000 ? notes[..2000] : notes,
            Status = p.Status >= ProspectStatus.Replied ? LeadStatus.Qualified : LeadStatus.Contacted,
            AssignedToId = CurrentUserId,
        };
        db.Leads.Add(lead);
        p.LeadId = lead.Id;
        p.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await activity.LogAsync("Created client from outreach", EntityType.Lead, lead.Id, lead.Company ?? lead.Name, CurrentUserId);
        return Ok(ToDto(p, DateTime.UtcNow));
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

    private static void ApplyAudit(Prospect p, SiteAuditResult a)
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

    private async Task<Prospect?> FindDuplicateAsync(string? phone, string? website, Guid? except)
    {
        var digits = PhoneKey(phone);
        var host = SiteAuditor.TryNormalize(website, out var u) ? u.Host.Replace("www.", "").ToLowerInvariant() : null;
        if (digits is null && host is null) return null;
        var candidates = await db.Prospects.AsNoTracking()
            .Where(p => p.Id != except && (p.Phone != null || p.Website != null))
            .Select(p => new Prospect { Id = p.Id, Name = p.Name, Phone = p.Phone, Website = p.Website })
            .ToListAsync();
        return candidates.FirstOrDefault(p =>
            (digits is not null && PhoneKey(p.Phone) == digits)
            || (host is not null && SiteAuditor.TryNormalize(p.Website, out var w) && w.Host.Replace("www.", "").ToLowerInvariant() == host));
    }

    /// <summary>Israeli numbers compared without the country code: "+972 50-123-4567" = "050 1234567".</summary>
    public static string? PhoneKey(string? phone)
    {
        var d = Regex.Replace(phone ?? "", @"\D", "");
        if (d.StartsWith("972")) d = d[3..];
        d = d.TrimStart('0');
        return d.Length >= 7 ? d : null;
    }

    private static string? Validate(SaveProspectRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Name)) return "Enter the business name.";
        if (!string.IsNullOrWhiteSpace(r.Website) && !SiteAuditor.TryNormalize(r.Website, out _)) return "The website should look like example.co.il.";
        if (!string.IsNullOrWhiteSpace(r.Email) && !r.Email.Contains('@')) return "The email address does not look right.";
        if (r.Language is { Length: > 0 } l && !ProspectMessages.Languages.Contains(l)) return "Language must be he, ru or en.";
        if (r.Score is < 0 or > 100) return "Score must be between 0 and 100.";
        return null;
    }

    private static void Apply(Prospect p, SaveProspectRequest r)
    {
        p.Name = Clean(r.Name, 200)!;
        p.GroupId = r.GroupId;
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
        p.Score = r.Score;
        if (r.Status is { } s) p.Status = s;
        p.NextContactAt = r.NextContactAt is { } next ? DateTime.SpecifyKind(next, DateTimeKind.Utc) : null;
        p.UpdatedAt = DateTime.UtcNow;
    }

    private static string? Clean(string? s, int max)
    {
        var t = s?.Trim();
        return string.IsNullOrEmpty(t) ? null : t.Length <= max ? t : t[..max];
    }

    private static ProspectDto ToDto(Prospect p, DateTime now) => new(
        p.Id, p.Name, p.GroupId, p.Group?.Name, p.City, p.Address, p.Phone, p.Website, p.Email, p.SocialUrl, p.ContactPerson, p.Language,
        p.Source, p.Status, p.Notes, p.AuditedAt, p.SiteReachable, p.Https, p.MobileFriendly, p.HasBooking, p.HasContactForm,
        p.HasWhatsApp, p.CopyrightYear, p.AuditError, ProspectMessages.Findings(p, now),
        p.ContactCount, p.LastContactAt, p.NextContactAt, p.LeadId, p.CreatedAt, p.UpdatedAt, p.Score);
}
