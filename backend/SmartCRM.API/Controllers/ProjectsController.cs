using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartCRM.Core.DTOs.Deals;
using SmartCRM.Core.DTOs.Projects;
using SmartCRM.Core.Entities;
using SmartCRM.Core.Interfaces;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Controllers;

/// <summary>
/// Client orders: requirements, estimate (locked once approved), work journal and metrics.
/// </summary>
[ApiController]
[Route("api/projects")]
[Authorize]
public class ProjectsController(AppDbContext db, IActivityLogRepository activity) : ControllerBase
{
    private static readonly ProjectStatus[] WonStatuses =
        [ProjectStatus.Approved, ProjectStatus.InProgress, ProjectStatus.Review, ProjectStatus.Completed];

    private string CurrentUserId =>
        User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)
        ?? throw new UnauthorizedAccessException();

    private IQueryable<Project> WithDetails() => db.Projects
        .Include(p => p.Lead)
        .Include(p => p.EstimateItems)
        .Include(p => p.LogEntries).ThenInclude(e => e.CreatedBy);

    // ── Projects ─────────────────────────────────────────────

    [HttpGet]
    public async Task<ActionResult<IEnumerable<ProjectSummaryDto>>> GetAll(
        [FromQuery] string? status, [FromQuery] Guid? leadId)
    {
        var query = WithDetails().AsNoTracking();
        if (!string.IsNullOrEmpty(status) && Enum.TryParse<ProjectStatus>(status, true, out var s))
            query = query.Where(p => p.Status == s);
        if (leadId.HasValue)
            query = query.Where(p => p.LeadId == leadId);

        var list = await query.OrderByDescending(p => p.UpdatedAt).ToListAsync();
        return Ok(list.Select(ToSummary));
    }

    [HttpGet("insights")]
    public async Task<ActionResult<ProjectInsightsDto>> GetInsights()
    {
        var all = await WithDetails().AsNoTracking().ToListAsync();
        var completed = all.Where(p => p.Status == ProjectStatus.Completed).ToList();
        var won = all.Count(p => WonStatuses.Contains(p.Status));
        var lost = all.Count(p => p.Status == ProjectStatus.Cancelled);
        var decided = won + lost;

        var completedMetrics = completed.Select(Metrics).ToList();
        var variances = completedMetrics.Where(m => m.HoursVariancePercent.HasValue)
            .Select(m => m.HoursVariancePercent!.Value).ToList();
        var rates = completedMetrics.Where(m => m.EffectiveHourlyRate.HasValue)
            .Select(m => m.EffectiveHourlyRate!.Value).ToList();

        return Ok(new ProjectInsightsDto(
            TotalProjects: all.Count,
            ActiveProjects: all.Count(p => p.Status is ProjectStatus.InProgress or ProjectStatus.Review),
            CompletedProjects: completed.Count,
            BidsSent: all.Count,
            BidsWon: won,
            BidsLost: lost,
            WinRatePercent: decided == 0 ? null : Math.Round(100m * won / decided, 1),
            AvgHoursVariancePercent: variances.Count == 0 ? null : Math.Round(variances.Average(), 1),
            AvgEffectiveHourlyRate: rates.Count == 0 ? null : Math.Round(rates.Average(), 0),
            RevenueCompleted: completed.Sum(Price),
            RevenueInProgress: all.Where(p => p.Status is ProjectStatus.Approved or ProjectStatus.InProgress or ProjectStatus.Review)
                                  .Sum(Price)));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ProjectDetailDto>> GetById(Guid id)
    {
        var project = await WithDetails().AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
        return project is null ? NotFound() : Ok(ToDetail(project));
    }

    [HttpPost]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProjectDetailDto>> Create([FromBody] CreateProjectRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Title)) return BadRequest("Title is required.");

        var project = new Project
        {
            Title = r.Title.Trim(),
            Requirements = r.Requirements,
            Status = r.Status ?? ProjectStatus.Bid,
            Platform = r.Platform,
            ProjectUrl = r.ProjectUrl,
            Currency = string.IsNullOrWhiteSpace(r.Currency) ? "ILS" : r.Currency,
            HourlyRate = r.HourlyRate ?? 0,
            ClientBudget = r.ClientBudget,
            AgreedPrice = r.AgreedPrice,
            StartDate = ToUtc(r.StartDate),
            DueDate = ToUtc(r.DueDate),
            LeadId = r.LeadId,
        };
        db.Projects.Add(project);
        await db.SaveChangesAsync();
        await activity.LogAsync("Created project", EntityType.Project, project.Id, project.Title, CurrentUserId);

        return CreatedAtAction(nameof(GetById), new { id = project.Id }, await LoadDetail(project.Id));
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProjectDetailDto>> Update(Guid id, [FromBody] UpdateProjectRequest r)
    {
        var p = await db.Projects.FindAsync(id);
        if (p is null) return NotFound();

        var oldStatus = p.Status;
        if (r.Title is not null) p.Title = r.Title.Trim();
        if (r.Requirements is not null) p.Requirements = r.Requirements;
        if (r.Platform is not null) p.Platform = r.Platform;
        if (r.ProjectUrl is not null) p.ProjectUrl = r.ProjectUrl;
        if (r.Currency is not null) p.Currency = r.Currency;
        if (r.HourlyRate.HasValue) p.HourlyRate = r.HourlyRate.Value;
        if (r.ClientBudget.HasValue) p.ClientBudget = r.ClientBudget;
        if (r.AgreedPrice.HasValue) p.AgreedPrice = r.AgreedPrice;
        if (r.ProgressPercent.HasValue) p.ProgressPercent = Math.Clamp(r.ProgressPercent.Value, 0, 100);
        if (r.StartDate.HasValue) p.StartDate = ToUtc(r.StartDate);
        if (r.DueDate.HasValue) p.DueDate = ToUtc(r.DueDate);
        if (r.Retrospective is not null) p.Retrospective = r.Retrospective;
        if (r.LeadId.HasValue) p.LeadId = r.LeadId;
        if (r.Status.HasValue) ApplyStatus(p, r.Status.Value);
        p.UpdatedAt = DateTime.UtcNow;

        await db.SaveChangesAsync();
        var action = p.Status != oldStatus ? $"Moved project to {p.Status}" : "Updated project";
        await activity.LogAsync(action, EntityType.Project, p.Id, p.Title, CurrentUserId);
        return Ok(await LoadDetail(id));
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var p = await db.Projects.FindAsync(id);
        if (p is null) return NotFound();
        db.Projects.Remove(p);
        await db.SaveChangesAsync();
        await activity.LogAsync("Deleted project", EntityType.Project, id, p.Title, CurrentUserId);
        return NoContent();
    }

    // ── Estimate ─────────────────────────────────────────────

    [HttpPost("{id:guid}/estimate")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProjectDetailDto>> AddEstimateItem(Guid id, [FromBody] EstimateItemRequest r)
    {
        var p = await db.Projects.Include(x => x.EstimateItems).FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();
        if (p.IsEstimateLocked) return Conflict("Estimate is approved and locked. Reopen it to make changes.");
        if (string.IsNullOrWhiteSpace(r.Title) || r.Hours < 0) return BadRequest("Title and non-negative hours are required.");

        db.EstimateItems.Add(new EstimateItem
        {
            ProjectId = id,
            Title = r.Title.Trim(),
            Description = r.Description,
            Hours = r.Hours,
            Rate = r.Rate,
            SortOrder = r.SortOrder ?? (p.EstimateItems.Count == 0 ? 0 : p.EstimateItems.Max(i => i.SortOrder) + 1),
        });
        p.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return Ok(await LoadDetail(id));
    }

    [HttpPut("{id:guid}/estimate/{itemId:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProjectDetailDto>> UpdateEstimateItem(Guid id, Guid itemId, [FromBody] EstimateItemRequest r)
    {
        var item = await db.EstimateItems.Include(i => i.Project)
            .FirstOrDefaultAsync(i => i.Id == itemId && i.ProjectId == id);
        if (item is null) return NotFound();
        if (item.Project.IsEstimateLocked) return Conflict("Estimate is approved and locked. Reopen it to make changes.");
        if (string.IsNullOrWhiteSpace(r.Title) || r.Hours < 0) return BadRequest("Title and non-negative hours are required.");

        item.Title = r.Title.Trim();
        item.Description = r.Description;
        item.Hours = r.Hours;
        item.Rate = r.Rate;
        if (r.SortOrder.HasValue) item.SortOrder = r.SortOrder.Value;
        item.Project.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return Ok(await LoadDetail(id));
    }

    [HttpDelete("{id:guid}/estimate/{itemId:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProjectDetailDto>> DeleteEstimateItem(Guid id, Guid itemId)
    {
        var item = await db.EstimateItems.Include(i => i.Project)
            .FirstOrDefaultAsync(i => i.Id == itemId && i.ProjectId == id);
        if (item is null) return NotFound();
        if (item.Project.IsEstimateLocked) return Conflict("Estimate is approved and locked. Reopen it to make changes.");

        db.EstimateItems.Remove(item);
        await db.SaveChangesAsync();
        return Ok(await LoadDetail(id));
    }

    /// <summary>Client approved the estimate: lock it and fix the agreed price.</summary>
    [HttpPost("{id:guid}/estimate/approve")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProjectDetailDto>> ApproveEstimate(Guid id)
    {
        var p = await db.Projects.Include(x => x.EstimateItems).FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();
        if (p.EstimateItems.Count == 0) return BadRequest("Add at least one estimate line first.");

        var total = p.EstimateItems.Sum(i => i.Hours * (i.Rate ?? p.HourlyRate));
        p.EstimateApprovedAt = DateTime.UtcNow;
        p.AgreedPrice ??= total;
        if (p.Status is ProjectStatus.Bid or ProjectStatus.Estimating) p.Status = ProjectStatus.Approved;
        p.UpdatedAt = DateTime.UtcNow;

        db.ProjectLogEntries.Add(new ProjectLogEntry
        {
            ProjectId = id,
            Type = LogEntryType.Note,
            Summary = $"Estimate approved: {p.EstimateItems.Sum(i => i.Hours):0.#} h, {total:0} {p.Currency}",
            CreatedById = CurrentUserId,
        });
        await db.SaveChangesAsync();
        await activity.LogAsync("Approved estimate", EntityType.Project, p.Id, p.Title, CurrentUserId);
        return Ok(await LoadDetail(id));
    }

    /// <summary>Unlock the estimate (e.g. after a change request). The reopening is recorded in the journal.</summary>
    [HttpPost("{id:guid}/estimate/reopen")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProjectDetailDto>> ReopenEstimate(Guid id)
    {
        var p = await db.Projects.FindAsync(id);
        if (p is null) return NotFound();
        if (!p.IsEstimateLocked) return Ok(await LoadDetail(id));

        p.EstimateApprovedAt = null;
        p.UpdatedAt = DateTime.UtcNow;
        db.ProjectLogEntries.Add(new ProjectLogEntry
        {
            ProjectId = id,
            Type = LogEntryType.Note,
            Summary = "Estimate reopened for changes",
            CreatedById = CurrentUserId,
        });
        await db.SaveChangesAsync();
        return Ok(await LoadDetail(id));
    }

    // ── Journal ──────────────────────────────────────────────

    [HttpPost("{id:guid}/log")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProjectDetailDto>> AddLogEntry(Guid id, [FromBody] LogEntryRequest r)
    {
        var p = await db.Projects.FindAsync(id);
        if (p is null) return NotFound();
        if (string.IsNullOrWhiteSpace(r.Summary)) return BadRequest("Summary is required.");
        if (r.Hours is < 0) return BadRequest("Hours cannot be negative.");

        var progress = r.ProgressPercent.HasValue ? Math.Clamp(r.ProgressPercent.Value, 0, 100) : (int?)null;
        db.ProjectLogEntries.Add(new ProjectLogEntry
        {
            ProjectId = id,
            Type = r.Type,
            Date = ToUtc(r.Date) ?? DateTime.UtcNow,
            Summary = r.Summary.Trim(),
            Details = r.Details,
            Hours = r.Hours ?? 0,
            ProgressPercent = progress,
            CreatedById = CurrentUserId,
        });

        if (progress.HasValue) p.ProgressPercent = progress.Value;
        if (r.Type == LogEntryType.WorkReport && p.Status == ProjectStatus.Approved)
        {
            p.Status = ProjectStatus.InProgress;
            p.StartDate ??= ToUtc(r.Date) ?? DateTime.UtcNow;
        }
        p.UpdatedAt = DateTime.UtcNow;

        await db.SaveChangesAsync();
        await activity.LogAsync($"Logged {r.Type}", EntityType.Project, p.Id, p.Title, CurrentUserId);
        return Ok(await LoadDetail(id));
    }

    [HttpDelete("{id:guid}/log/{entryId:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProjectDetailDto>> DeleteLogEntry(Guid id, Guid entryId)
    {
        var entry = await db.ProjectLogEntries.FirstOrDefaultAsync(e => e.Id == entryId && e.ProjectId == id);
        if (entry is null) return NotFound();
        db.ProjectLogEntries.Remove(entry);
        await db.SaveChangesAsync();
        return Ok(await LoadDetail(id));
    }

    // ── Helpers ──────────────────────────────────────────────

    private static void ApplyStatus(Project p, ProjectStatus status)
    {
        p.Status = status;
        if (status == ProjectStatus.InProgress) p.StartDate ??= DateTime.UtcNow;
        if (status == ProjectStatus.Completed)
        {
            p.CompletedAt ??= DateTime.UtcNow;
            p.ProgressPercent = 100;
        }
        else p.CompletedAt = null;
    }

    private static DateTime? ToUtc(DateTime? d) => d.HasValue
        ? (d.Value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(d.Value, DateTimeKind.Utc) : d.Value.ToUniversalTime())
        : null;

    private static decimal EstimateTotal(Project p) => p.EstimateItems.Sum(i => i.Hours * (i.Rate ?? p.HourlyRate));

    private static decimal Price(Project p) => p.AgreedPrice ?? EstimateTotal(p);

    private static ProjectMetricsDto Metrics(Project p)
    {
        var estHours = p.EstimateItems.Sum(i => i.Hours);
        var logged = p.LogEntries.Sum(e => e.Hours);
        var price = Price(p);
        var done = p.Status == ProjectStatus.Completed;
        return new ProjectMetricsDto(
            EstimateHours: estHours,
            EstimateTotal: EstimateTotal(p),
            LoggedHours: logged,
            EstimateUsedPercent: estHours == 0 ? null : Math.Round(logged / estHours * 100, 0),
            HoursVariancePercent: !done || estHours == 0 || logged == 0 ? null : Math.Round((logged - estHours) / estHours * 100, 1),
            EffectiveHourlyRate: !done || logged == 0 || price == 0 ? null : Math.Round(price / logged, 0),
            ChangeRequests: p.LogEntries.Count(e => e.Type == LogEntryType.ChangeRequest));
    }

    private static LeadSummaryDto? LeadOf(Project p) =>
        p.Lead is null ? null : new LeadSummaryDto(p.Lead.Id, p.Lead.Name, p.Lead.Company);

    private static ProjectSummaryDto ToSummary(Project p) => new(
        p.Id, p.Title, p.Status.ToString(), p.Platform, p.Currency, p.ClientBudget, p.AgreedPrice,
        p.ProgressPercent, p.DueDate, LeadOf(p), Metrics(p), p.CreatedAt, p.UpdatedAt);

    private static ProjectDetailDto ToDetail(Project p) => new(
        p.Id, p.Title, p.Requirements, p.Status.ToString(), p.Platform, p.ProjectUrl, p.Currency,
        p.HourlyRate, p.ClientBudget, p.AgreedPrice, p.EstimateApprovedAt, p.ProgressPercent,
        p.StartDate, p.DueDate, p.CompletedAt, p.Retrospective, LeadOf(p),
        p.EstimateItems.OrderBy(i => i.SortOrder).Select(i =>
        {
            var rate = i.Rate ?? p.HourlyRate;
            return new EstimateItemDto(i.Id, i.Title, i.Description, i.Hours, i.Rate, rate, i.Hours * rate, i.SortOrder);
        }),
        p.LogEntries.OrderByDescending(e => e.Date).ThenByDescending(e => e.CreatedAt).Select(e =>
            new LogEntryDto(e.Id, e.Type.ToString(), e.Date, e.Summary, e.Details, e.Hours,
                e.ProgressPercent, e.CreatedBy?.FullName, e.CreatedAt)),
        Metrics(p), p.CreatedAt, p.UpdatedAt);

    private async Task<ProjectDetailDto> LoadDetail(Guid id)
    {
        var p = await WithDetails().AsNoTracking().FirstAsync(x => x.Id == id);
        return ToDetail(p);
    }
}
