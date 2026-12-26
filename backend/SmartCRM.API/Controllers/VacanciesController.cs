using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Controllers;

/// <param name="Fit">Compared with the profile asked for, or with the one it suits best; null without profiles.</param>
public record VacancyDto(Guid Id, VacancyFacts Facts, VacancyStatus Status, string AddedBy, DateTime CreatedAt, DateTime UpdatedAt, Fit? Fit);
public record VacancyEventDto(Guid Id, VacancyEventKind Kind, string Text, string Author, bool ByUser, DateTime CreatedAt);
public record VacancyDetailsDto(VacancyDto Vacancy, List<Fit> Fits, List<VacancyEventDto> History);
public record VacancyStatusRequest(VacancyStatus Status);
public record VacancyCommentRequest(string? Text);
/// <param name="NextSearchAt">By the schedule; null when it is off.</param>
public record JobProfileDto(Guid Id, string Name, bool Enabled, JobCriteria Criteria, JobSearchSettings Search, DateTime? LastSearchAt, DateTime? NextSearchAt, DateTime UpdatedAt);
/// <param name="Search">Null keeps the saved settings.</param>
public record SaveJobProfileRequest(string? Name, JobCriteria? Criteria, bool Enabled = true, JobSearchSettings? Search = null);
public record JobSearchRunDto(Guid Id, Guid ProfileId, string ProfileName, bool Manual, JobSearchReport Report, DateTime StartedAt);
public record VacancySourceDto(string Name, string About, string? Url);
/// <param name="MailBoards">Boards whose job alert emails are read.</param>
public record VacancySourcesDto(List<VacancySourceDto> Sources, bool MailConnected, IReadOnlyList<string> MailBoards, bool TelegramLinked);

/// <summary>
/// Find job: vacancies the user and his assistants collected, compared with his search profiles. Every user sees only his own.
/// Separate from Find work, which looks for orders and freelance projects.
/// </summary>
[ApiController]
[Route("api/vacancies")]
[Authorize]
public class VacanciesController(AppDbContext db, VacancySearch search, VacancyMail mail) : ControllerBase
{
    private const int MaxListed = 1000;
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)!;

    [HttpGet]
    public async Task<ActionResult<List<VacancyDto>>> List([FromQuery] Guid? profileId, CancellationToken ct)
    {
        var profiles = await Profiles(profileId, ct);
        if (profileId is not null && profiles.Count == 0) return NotFound();
        var list = await db.Vacancies.AsNoTracking().Where(v => v.UserId == UserId).OrderByDescending(v => v.CreatedAt).Take(MaxListed).ToListAsync(ct);
        return Sorted(list, profiles).ToList();
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<VacancyDetailsDto>> Get(Guid id, CancellationToken ct) =>
        await db.Vacancies.AsNoTracking().FirstOrDefaultAsync(v => v.Id == id && v.UserId == UserId, ct) is { } v ? await Details(v, ct) : NotFound();

    [HttpPost]
    public async Task<ActionResult<VacancyDetailsDto>> Create([FromBody] VacancyFacts facts, CancellationToken ct)
    {
        facts = VacancyRules.Clean(facts);
        if (VacancyRules.Check(facts) is { } error) return BadRequest(new { message = error });
        if (await VacancyRules.FindSame(db, UserId, facts, null, ct) is not null) return Conflict(new { message = "This vacancy is already in the list." });
        var author = await Author(ct);
        var v = new Vacancy { UserId = UserId, AddedBy = author };
        VacancyRules.SetFacts(v, facts);
        db.Vacancies.Add(v);
        db.VacancyEvents.Add(VacancyRules.Note(v, VacancyEventKind.Added, facts.Source ?? "", author, byUser: true));
        await db.SaveChangesAsync(ct);
        return await Details(v, ct);
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<VacancyDetailsDto>> Update(Guid id, [FromBody] VacancyFacts facts, CancellationToken ct)
    {
        if (await Own(id, ct) is not { } v) return NotFound();
        facts = VacancyRules.Clean(facts);
        if (VacancyRules.Check(facts) is { } error) return BadRequest(new { message = error });
        if (await VacancyRules.FindSame(db, UserId, facts, id, ct) is not null) return Conflict(new { message = "Another vacancy in the list has the same link, or the same title and company." });
        var changed = VacancyRules.Changed(v.Facts, facts);
        if (changed.Count > 0)
        {
            VacancyRules.SetFacts(v, facts);
            db.VacancyEvents.Add(VacancyRules.Note(v, VacancyEventKind.Changed, string.Join(", ", changed), await Author(ct), byUser: true));
            await db.SaveChangesAsync(ct);
        }
        return await Details(v, ct);
    }

    [HttpPost("{id:guid}/status")]
    public async Task<ActionResult<VacancyDetailsDto>> SetStatus(Guid id, VacancyStatusRequest r, CancellationToken ct)
    {
        if (!Enum.IsDefined(r.Status)) return BadRequest(new { message = "Unknown status." });
        if (await Own(id, ct) is not { } v) return NotFound();
        if (v.Status != r.Status)
        {
            db.VacancyEvents.Add(VacancyRules.Note(v, VacancyEventKind.Status, $"{v.Status} → {r.Status}", await Author(ct), byUser: true));
            v.Status = r.Status;
            await db.SaveChangesAsync(ct);
        }
        return await Details(v, ct);
    }

    [HttpPost("{id:guid}/comments")]
    public async Task<ActionResult<VacancyDetailsDto>> Comment(Guid id, VacancyCommentRequest r, CancellationToken ct)
    {
        var text = r.Text?.Trim() ?? "";
        if (text.Length is 0 or > VacancyRules.MaxComment) return BadRequest(new { message = $"Write a comment, up to {VacancyRules.MaxComment} characters." });
        if (await Own(id, ct) is not { } v) return NotFound();
        db.VacancyEvents.Add(VacancyRules.Note(v, VacancyEventKind.Comment, text, await Author(ct), byUser: true));
        await db.SaveChangesAsync(ct);
        return await Details(v, ct);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct) =>
        await db.Vacancies.Where(v => v.Id == id && v.UserId == UserId).ExecuteDeleteAsync(ct) > 0 ? NoContent() : NotFound();

    // ── Search profiles ───────────────────────────────────────────

    [HttpGet("profiles")]
    public async Task<List<JobProfileDto>> ListProfiles(CancellationToken ct) =>
        (await db.JobProfiles.AsNoTracking().Where(p => p.UserId == UserId).OrderBy(p => p.CreatedAt).ToListAsync(ct)).Select(ToDto).ToList();

    [HttpPost("profiles")]
    public async Task<ActionResult<JobProfileDto>> CreateProfile(SaveJobProfileRequest r, CancellationToken ct)
    {
        if (await db.JobProfiles.CountAsync(p => p.UserId == UserId, ct) >= VacancyRules.MaxProfiles) return BadRequest(new { message = $"At most {VacancyRules.MaxProfiles} profiles." });
        var p = new JobProfile { UserId = UserId };
        db.JobProfiles.Add(p);
        return await SaveProfile(p, r, ct);
    }

    [HttpPut("profiles/{id:guid}")]
    public async Task<ActionResult<JobProfileDto>> UpdateProfile(Guid id, SaveJobProfileRequest r, CancellationToken ct) =>
        await db.JobProfiles.FirstOrDefaultAsync(p => p.Id == id && p.UserId == UserId, ct) is { } p ? await SaveProfile(p, r, ct) : NotFound();

    [HttpDelete("profiles/{id:guid}")]
    public async Task<IActionResult> DeleteProfile(Guid id, CancellationToken ct) =>
        await db.JobProfiles.Where(p => p.Id == id && p.UserId == UserId).ExecuteDeleteAsync(ct) > 0 ? NoContent() : NotFound();

    private async Task<ActionResult<JobProfileDto>> SaveProfile(JobProfile p, SaveJobProfileRequest r, CancellationToken ct)
    {
        var name = r.Name?.Trim() ?? "";
        var criteria = VacancyRules.Clean(r.Criteria ?? new JobCriteria());
        if (VacancyRules.Check(name, criteria) is { } error) return BadRequest(new { message = error });
        var settings = VacancyRules.Clean(r.Search ?? p.Search);
        if (VacancyRules.Check(settings) is { } wrong) return BadRequest(new { message = wrong });
        (p.Name, p.Criteria, p.Search, p.Enabled, p.UpdatedAt) = (name, criteria, settings, r.Enabled, DateTime.UtcNow);
        await db.SaveChangesAsync(ct);
        return ToDto(p);
    }

    // ── Search ────────────────────────────────────────────────────

    /// <summary>Searches now, also when the schedule or the profile is off.</summary>
    [HttpPost("profiles/{id:guid}/search")]
    public async Task<ActionResult<JobSearchRunDto>> Search(Guid id, CancellationToken ct) =>
        await db.JobProfiles.AnyAsync(p => p.Id == id && p.UserId == UserId, ct) ? ToDto(await search.RunAsync(id, manual: true, DateTime.UtcNow, ct)) : NotFound();

    [HttpGet("searches")]
    public async Task<List<JobSearchRunDto>> Searches(CancellationToken ct) =>
        (await db.JobSearchRuns.AsNoTracking().Where(r => r.UserId == UserId).OrderByDescending(r => r.StartedAt).Take(50).ToListAsync(ct)).Select(ToDto).ToList();

    [HttpGet("sources")]
    public async Task<VacancySourcesDto> Sources(CancellationToken ct) => new(
        [.. VacancySources.All.Select(s => new VacancySourceDto(s.Name, s.About, $"https://{s.Host}")), new(VacancySources.Mail, "Vacancies that job boards send to your mailbox", null)],
        await mail.IsConnected(UserId, ct), VacancyMailParser.Names, await db.Users.AnyAsync(u => u.Id == UserId && u.TelegramChatId != null, ct));

    // ── Shared ────────────────────────────────────────────────────

    /// <summary>What fits first, then what to clarify; inside each the higher score, then the newer.</summary>
    public static IEnumerable<VacancyDto> Sorted(IEnumerable<Vacancy> list, List<JobProfile> profiles)
    {
        var now = DateTime.UtcNow;
        return list.Select(v => ToDto(v, JobFit.Best(v.Facts, profiles, now)))
            .OrderBy(v => v.Fit?.Group ?? FitGroup.Fits).ThenByDescending(v => v.Fit?.Score ?? 0).ThenByDescending(v => v.CreatedAt);
    }

    private Task<List<JobProfile>> Profiles(Guid? id, CancellationToken ct) =>
        db.JobProfiles.AsNoTracking().Where(p => p.UserId == UserId && (id == null ? p.Enabled : p.Id == id)).OrderBy(p => p.CreatedAt).ToListAsync(ct);

    private Task<Vacancy?> Own(Guid id, CancellationToken ct) => db.Vacancies.FirstOrDefaultAsync(v => v.Id == id && v.UserId == UserId, ct);

    private async Task<VacancyDetailsDto> Details(Vacancy v, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var profiles = await Profiles(null, ct);
        var history = await db.VacancyEvents.AsNoTracking().Where(e => e.VacancyId == v.Id).OrderByDescending(e => e.CreatedAt).Take(200)
            .Select(e => new VacancyEventDto(e.Id, e.Kind, e.Text, e.AuthorName, e.ByUser, e.CreatedAt)).ToListAsync(ct);
        return new(ToDto(v, JobFit.Best(v.Facts, profiles, now)), profiles.Select(p => JobFit.Evaluate(v.Facts, p, now)).ToList(), history);
    }

    private async Task<string> Author(CancellationToken ct)
    {
        var name = await db.Users.Where(u => u.Id == UserId).Select(u => u.FullName).FirstOrDefaultAsync(ct);
        return string.IsNullOrWhiteSpace(name) ? "User" : name.Length > 100 ? name[..100] : name;
    }

    private static VacancyDto ToDto(Vacancy v, Fit? fit) => new(v.Id, v.Facts, v.Status, v.AddedBy, v.CreatedAt, v.UpdatedAt, fit);
    private static JobProfileDto ToDto(JobProfile p) => new(p.Id, p.Name, p.Enabled, p.Criteria, p.Search, p.LastSearchAt, VacancySearch.NextAt(p, DateTime.UtcNow), p.UpdatedAt);
    private static JobSearchRunDto ToDto(JobSearchRun r) => new(r.Id, r.ProfileId, r.ProfileName, r.Manual, r.Report, r.StartedAt);
}
