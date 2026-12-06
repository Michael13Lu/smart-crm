using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Services;
using SmartCRM.Core.Domain;
using SmartCRM.Core.Entities;
using SmartCRM.Core.Interfaces;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Controllers;

public record JobLeadDto(
    Guid Id, string Source, string Url, string Title, string? Description, string? Skills,
    string BudgetType, decimal? BudgetMin, decimal? BudgetMax, string Currency, decimal? BudgetUsd, string BudgetText,
    int? BidCount, decimal? AverageBid, DateTime PostedAt, DateTime FoundAt,
    int Score, string? ScoreReasons, JobLeadStatus Status, DateTime? NotifiedAt, Guid? ProjectId);

public record FindWorkSettingsDto(
    bool Enabled, string Skills, string Keywords, string StopWords,
    decimal MinBudgetUsd, decimal MinHourlyUsd, int MaxBids, int MaxAgeHours,
    bool NotifyTelegram, int NotifyMinScore,
    DateTime? LastRunAt, string? LastRunSummary, string? LastError);

public record SaveFindWorkSettingsRequest(
    bool Enabled, string Skills, string? Keywords, string? StopWords,
    decimal MinBudgetUsd, decimal MinHourlyUsd, int MaxBids, int MaxAgeHours,
    bool NotifyTelegram, int NotifyMinScore);

public record UpdateJobLeadRequest(JobLeadStatus Status);

/// <summary>
/// Client search ("Find work"): listings found on freelance platforms, their status,
/// turning one into an order, and the search settings.
/// </summary>
[ApiController]
[Route("api/find-work")]
[Authorize]
public class FindWorkController(AppDbContext db, LeadSearchService search, IActivityLogRepository activity) : ControllerBase
{
    private string CurrentUserId =>
        User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)
        ?? throw new UnauthorizedAccessException();

    /// <summary>
    /// Found listings. Without a status: everything except skipped.
    /// <paramref name="search"/>: every word must appear in the title, description or skills (any case).
    /// <paramref name="source"/>: one platform only ("Freelancer.com", "Himalayas"…).
    /// <paramref name="sort"/>: "found" (default, newest found first), "posted" (newest on the platform first),
    /// "score" (best first), "bids" (fewest bids first, platforms that do not show bids last),
    /// "budget" (fixed budgets, largest first, then monthly pay, then hourly rates).
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<JobLeadDto>>> GetAll(
        [FromQuery] string? status, [FromQuery] string? search, [FromQuery] string? sort, [FromQuery] string? source,
        [FromQuery] int limit = 200)
    {
        var query = db.JobLeads.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(source)) query = query.Where(l => l.Source == source);
        if (!string.IsNullOrEmpty(status) && Enum.TryParse<JobLeadStatus>(status, true, out var s))
            query = query.Where(l => l.Status == s);
        else
            query = query.Where(l => l.Status != JobLeadStatus.Skipped);

        foreach (var word in (search ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(10))
        {
            // Escaped, so "50%" and "my_app" are searched as typed (without an escape character Npgsql sends ESCAPE '')
            var q = "%" + word.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_") + "%";
            query = query.Where(l => EF.Functions.ILike(l.Title, q, @"\")
                                     || (l.Description != null && EF.Functions.ILike(l.Description, q, @"\"))
                                     || (l.Skills != null && EF.Functions.ILike(l.Skills, q, @"\")));
        }

        IOrderedQueryable<JobLead> ordered = sort?.ToLowerInvariant() switch
        {
            "posted" => query.OrderByDescending(l => l.PostedAt),
            "score" => query.OrderByDescending(l => l.Score).ThenByDescending(l => l.PostedAt),
            "bids" => query.OrderBy(l => l.BidCount == null).ThenBy(l => l.BidCount).ThenByDescending(l => l.PostedAt),
            // $25/h, $4,000/month and $1,500 fixed are not comparable: fixed first, then monthly, then hourly, no budget last
            "budget" => query.OrderBy(l => l.BudgetUsd == null)
                .ThenBy(l => l.BudgetType == "fixed" ? 0 : l.BudgetType == "monthly" ? 1 : 2)
                .ThenByDescending(l => l.BudgetUsd).ThenByDescending(l => l.PostedAt),
            _ => query.OrderByDescending(l => l.FoundAt).ThenByDescending(l => l.Score),
        };
        var list = await ordered.Take(Math.Clamp(limit, 1, 500)).ToListAsync();
        return Ok(list.Select(ToDto));
    }

    [HttpPatch("{id:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<JobLeadDto>> Update(Guid id, [FromBody] UpdateJobLeadRequest r)
    {
        var lead = await db.JobLeads.FirstOrDefaultAsync(l => l.Id == id);
        if (lead is null) return NotFound();
        lead.Status = r.Status;
        lead.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return Ok(ToDto(lead));
    }

    /// <summary>Creates an order in "Found" from the listing (once) and returns its id.</summary>
    [HttpPost("{id:guid}/order")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<JobLeadDto>> CreateOrder(Guid id)
    {
        var lead = await db.JobLeads.FirstOrDefaultAsync(l => l.Id == id);
        if (lead is null) return NotFound();
        if (lead.ProjectId is { } existing && await db.Projects.AnyAsync(p => p.Id == existing))
            return Ok(ToDto(lead));

        var now = DateTime.UtcNow;
        var p = new Project
        {
            Title = lead.Title,
            Requirements = lead.Description,
            NextAction = "Read the brief, check the client, decide on a bid",
            Platform = lead.Source,
            ProjectUrl = lead.Url,
            Technologies = lead.Skills is { Length: > 500 } t ? t[..499] + "…" : lead.Skills,
            Currency = lead.Currency.Length == 3 ? lead.Currency : "USD",
            ClientBudget = lead.BudgetMin ?? lead.BudgetMax,
            ClientBudgetMax = lead.BudgetMin.HasValue ? lead.BudgetMax : null,
        };
        ProjectWorkflow.ApplyStatus(p, ProjectStatus.Found, now);
        db.Projects.Add(p);
        db.ProjectLogEntries.Add(new ProjectLogEntry
        {
            ProjectId = p.Id,
            Type = LogEntryType.StatusChange,
            Date = now,
            Summary = $"Card created from client search ({lead.Source}) — Found",
            CreatedById = CurrentUserId,
        });
        var reminders = ProjectWorkflow.SyncReminders(p, p.Reminders);
        db.Reminders.AddRange(reminders.Added);

        lead.ProjectId = p.Id;
        if (lead.Status == JobLeadStatus.New) lead.Status = JobLeadStatus.Interesting;
        lead.UpdatedAt = now;
        await db.SaveChangesAsync();
        await activity.LogAsync("Created project from client search", EntityType.Project, p.Id, p.Title, CurrentUserId);
        return Ok(ToDto(lead));
    }

    /// <summary>Platforms that have listings, for the filter.</summary>
    [HttpGet("sources")]
    public async Task<ActionResult<IEnumerable<string>>> GetSources() =>
        Ok(await db.JobLeads.Select(l => l.Source).Distinct().OrderBy(s => s).ToListAsync());

    [HttpGet("settings")]
    public async Task<ActionResult<FindWorkSettingsDto>> GetSettings() => Ok(ToDto(await search.GetSettingsAsync()));

    [HttpPut("settings")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<FindWorkSettingsDto>> SaveSettings([FromBody] SaveFindWorkSettingsRequest r)
    {
        var skills = LeadScorer.Lines(r.Skills);
        if (skills.Count == 0) return BadRequest(new { message = "Add at least one skill to search in." });
        if (r.MinBudgetUsd < 0 || r.MinHourlyUsd < 0) return BadRequest(new { message = "Budgets cannot be negative." });
        if (r.MaxBids is < 1 or > 1000) return BadRequest(new { message = "Max bids must be between 1 and 1000." });
        if (r.MaxAgeHours is < 1 or > 720) return BadRequest(new { message = "Max age must be between 1 and 720 hours." });
        if (r.NotifyMinScore is < 0 or > 100) return BadRequest(new { message = "Telegram score must be between 0 and 100." });

        var s = await search.GetSettingsAsync();
        s.Enabled = r.Enabled;
        s.Skills = Join(skills, 2000);
        s.Keywords = Join(LeadScorer.Lines(r.Keywords), 2000);
        s.StopWords = Join(LeadScorer.Lines(r.StopWords), 2000);
        s.MinBudgetUsd = r.MinBudgetUsd;
        s.MinHourlyUsd = r.MinHourlyUsd;
        s.MaxBids = r.MaxBids;
        s.MaxAgeHours = r.MaxAgeHours;
        s.NotifyTelegram = r.NotifyTelegram;
        s.NotifyMinScore = r.NotifyMinScore;
        await db.SaveChangesAsync();
        return Ok(ToDto(s));
    }

    /// <summary>Runs the search now (even when the automatic search is off).</summary>
    [HttpPost("run")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<LeadSearchRunResult>> Run(CancellationToken ct) =>
        Ok(await search.RunAsync(DateTime.UtcNow, force: true, ct));

    private static string Join(IReadOnlyList<string> items, int max)
    {
        var text = string.Join('\n', items);
        return text.Length <= max ? text : text[..max];
    }

    private static JobLeadDto ToDto(JobLead l) => new(
        l.Id, l.Source, l.Url, l.Title, l.Description, l.Skills,
        l.BudgetType, l.BudgetMin, l.BudgetMax, l.Currency, l.BudgetUsd, LeadSearchService.Budget(l),
        l.BidCount, l.AverageBid, l.PostedAt, l.FoundAt,
        l.Score, l.ScoreReasons, l.Status, l.NotifiedAt, l.ProjectId);

    private static FindWorkSettingsDto ToDto(LeadSearchSettings s) => new(
        s.Enabled, s.Skills, s.Keywords, s.StopWords, s.MinBudgetUsd, s.MinHourlyUsd, s.MaxBids, s.MaxAgeHours,
        s.NotifyTelegram, s.NotifyMinScore, s.LastRunAt, s.LastRunSummary, s.LastError);
}
