using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Mapping;
using SmartCRM.Core.Domain;
using SmartCRM.Core.DTOs.Projects;
using SmartCRM.Core.Entities;
using SmartCRM.Core.Interfaces;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Controllers;

/// <summary>
/// Client orders from the listing to the money: card, questions, estimate, journal,
/// payments, resources, reminders and the "what to do now" agenda.
/// </summary>
[ApiController]
[Route("api/projects")]
[Authorize]
public class ProjectsController(AppDbContext db, IActivityLogRepository activity) : ControllerBase
{
    private const string Locked = "Estimate is approved and locked. Reopen it to make changes.";

    private string CurrentUserId =>
        User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)
        ?? throw new UnauthorizedAccessException();

    private IQueryable<Project> WithDetails() => db.Projects
        .Include(p => p.Lead)
        .Include(p => p.EstimateItems)
        .Include(p => p.Questions)
        .Include(p => p.Resources)
        .Include(p => p.Reminders)
        .Include(p => p.LogEntries).ThenInclude(e => e.CreatedBy)
        .AsSplitQuery();

    /// <summary>Tracked project with what status/reminder rules need.</summary>
    private Task<Project?> LoadForUpdate(Guid id) => db.Projects
        .Include(p => p.Reminders)
        .Include(p => p.Questions)
        .Include(p => p.EstimateItems)
        .AsSplitQuery()
        .FirstOrDefaultAsync(p => p.Id == id);

    // ── Read ─────────────────────────────────────────────────

    [HttpGet]
    public async Task<ActionResult<IEnumerable<ProjectSummaryDto>>> GetAll(
        [FromQuery] string? status, [FromQuery] Guid? leadId, [FromQuery] string? search)
    {
        var query = WithDetails().AsNoTracking();
        if (!string.IsNullOrEmpty(status) && Enum.TryParse<ProjectStatus>(status, true, out var s))
            query = query.Where(p => p.Status == s);
        if (leadId.HasValue)
            query = query.Where(p => p.LeadId == leadId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = $"%{search.Trim()}%";
            query = query.Where(p =>
                EF.Functions.ILike(p.Title, q) ||
                (p.NextAction != null && EF.Functions.ILike(p.NextAction, q)) ||
                (p.Platform != null && EF.Functions.ILike(p.Platform, q)) ||
                (p.Lead != null && (EF.Functions.ILike(p.Lead.Name, q) ||
                                    (p.Lead.Company != null && EF.Functions.ILike(p.Lead.Company, q)))));
        }

        var list = await query.OrderByDescending(p => p.UpdatedAt).ToListAsync();
        return Ok(list.Select(ProjectMapper.ToSummary));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ProjectDetailDto>> GetById(Guid id)
    {
        var project = await WithDetails().AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
        return project is null ? NotFound() : Ok(ProjectMapper.ToDetail(project, DateTime.UtcNow));
    }

    [HttpGet("insights")]
    public async Task<ActionResult<ProjectInsightsDto>> GetInsights()
    {
        var all = await WithDetails().AsNoTracking().ToListAsync();
        var won = all.Count(p => ProjectWorkflow.WonStatuses.Contains(p.Status));
        var lost = all.Count(p => p.Status == ProjectStatus.Lost);
        var bidsSent = all.Count(p => p.BidSentAt != null || ProjectWorkflow.WonStatuses.Contains(p.Status));

        var variances = all.Where(p => p.IsWorkDone).Select(ProjectMapper.Metrics)
            .Where(m => m.HoursVariancePercent.HasValue).Select(m => m.HoursVariancePercent!.Value).ToList();

        var money = all.GroupBy(p => p.Currency).OrderBy(g => g.Key).Select(g =>
        {
            var rates = g.Where(p => p.IsWorkDone).Select(ProjectMapper.Metrics)
                .Where(m => m.EffectiveHourlyRate.HasValue).Select(m => m.EffectiveHourlyRate!.Value).ToList();
            return new CurrencyMoneyDto(
                Currency: g.Key,
                Received: g.Sum(p => p.PaidAmount ?? 0),
                AwaitingPayment: g.Where(p => p.Status == ProjectStatus.Delivered)
                                  .Sum(p => Math.Max(0, ProjectMapper.Price(p) - (p.PaidAmount ?? 0))),
                InProgress: g.Where(p => p.Status is ProjectStatus.Agreed or ProjectStatus.InProgress).Sum(ProjectMapper.Price),
                AvgEffectiveHourlyRate: rates.Count == 0 ? null : Math.Round(rates.Average(), 0));
        }).ToList();

        return Ok(new ProjectInsightsDto(
            TotalProjects: all.Count,
            ActiveProjects: all.Count(p => p.Status is ProjectStatus.Agreed or ProjectStatus.InProgress),
            CompletedProjects: all.Count(p => p.Status == ProjectStatus.Paid),
            BidsSent: bidsSent,
            BidsWon: won,
            BidsLost: lost,
            WinRatePercent: won + lost == 0 ? null : Math.Round(100m * won / (won + lost), 1),
            AvgHoursVariancePercent: variances.Count == 0 ? null : Math.Round(variances.Average(), 1),
            Money: money));
    }

    /// <summary>
    /// "What to do now": reminders and tasks due by <paramref name="until"/> (end of the user's day),
    /// overdue items, orders waiting for a reply and orders waiting for payment.
    /// </summary>
    [HttpGet("agenda")]
    public async Task<ActionResult<AgendaDto>> GetAgenda([FromQuery] DateTime? until)
    {
        var now = DateTime.UtcNow;
        var end = ToUtc(until) ?? now.Date.AddDays(1);

        var reminders = await db.Reminders.AsNoTracking()
            .Include(r => r.Project)
            .Where(r => r.Status == ReminderStatus.Scheduled && r.RemindAt <= end
                        && r.Project.Status != ProjectStatus.Paid && r.Project.Status != ProjectStatus.Lost)
            .OrderBy(r => r.DueAt)
            .ToListAsync();

        var tasks = await db.Tasks.AsNoTracking()
            .Where(t => t.Status != Core.Entities.TaskStatus.Done && t.DueDate != null && t.DueDate <= end)
            .OrderBy(t => t.DueDate)
            .ToListAsync();

        var items = reminders.Select(r => new AgendaItemDto(
                Kind: r.Kind.ToString(),
                Title: ProjectMapper.ReminderTitle(r.Kind, r.Project.Status),
                Subtitle: r.Project.Title,
                Date: r.DueAt,
                IsOverdue: r.DueAt < now,
                ProjectId: r.ProjectId,
                ReminderId: r.Id,
                TaskId: null))
            .Concat(tasks.Select(t => new AgendaItemDto(
                Kind: "Task",
                Title: t.Title,
                Subtitle: t.Priority.ToString() + " priority",
                Date: t.DueDate,
                IsOverdue: t.DueDate < now,
                ProjectId: null,
                ReminderId: null,
                TaskId: t.Id)))
            .OrderBy(i => i.Date)
            .ToList();

        var waiting = await WithDetails().AsNoTracking()
            .Where(p => p.Status == ProjectStatus.BidSent || p.Status == ProjectStatus.Delivered)
            .ToListAsync();

        return Ok(new AgendaDto(
            Overdue: items.Where(i => i.IsOverdue),
            Today: items.Where(i => !i.IsOverdue),
            AwaitingReply: waiting.Where(p => p.Status == ProjectStatus.BidSent)
                                  .OrderBy(p => p.NextContactAt ?? p.BidSentAt).Select(ProjectMapper.ToSummary),
            AwaitingPayment: waiting.Where(p => p.Status == ProjectStatus.Delivered)
                                    .OrderBy(p => p.ExpectedPaymentAt ?? p.DeliveredAt).Select(ProjectMapper.ToSummary)));
    }

    // ── Create / edit card ───────────────────────────────────

    [HttpPost]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProjectDetailDto>> Create([FromBody] SaveProjectRequest r)
    {
        var error = Validate(r);
        if (error is not null) return BadRequest(error);

        var p = new Project { Status = r.Status ?? ProjectStatus.Found };
        Apply(p, r);
        ProjectWorkflow.ApplyStatus(p, p.Status, DateTime.UtcNow);
        db.Projects.Add(p);
        Log(p, LogEntryType.StatusChange, $"Card created — {ProjectMapper.StatusLabel(p.Status)}");
        SyncReminders(p);

        await db.SaveChangesAsync();
        await activity.LogAsync("Created project", EntityType.Project, p.Id, p.Title, CurrentUserId);
        return CreatedAtAction(nameof(GetById), new { id = p.Id }, await LoadDetail(p.Id));
    }

    /// <summary>Replaces all editable card fields (what the edit form sends). Null clears a field.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProjectDetailDto>> Update(Guid id, [FromBody] SaveProjectRequest r)
    {
        var error = Validate(r);
        if (error is not null) return BadRequest(error);
        var p = await LoadForUpdate(id);
        if (p is null) return NotFound();

        Apply(p, r);
        if (r.Status.HasValue) ChangeStatus(p, r.Status.Value);
        p.UpdatedAt = DateTime.UtcNow;
        SyncReminders(p);

        await db.SaveChangesAsync();
        await activity.LogAsync("Updated project", EntityType.Project, p.Id, p.Title, CurrentUserId);
        return Ok(await LoadDetail(id));
    }

    [HttpPatch("{id:guid}/status")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProjectDetailDto>> UpdateStatus(Guid id, [FromBody] UpdateStatusRequest r)
    {
        var p = await LoadForUpdate(id);
        if (p is null) return NotFound();
        if (!Enum.IsDefined(r.Status)) return BadRequest("Unknown status.");

        var old = p.Status;
        ChangeStatus(p, r.Status);
        p.UpdatedAt = DateTime.UtcNow;
        SyncReminders(p);

        await db.SaveChangesAsync();
        if (old != p.Status)
            await activity.LogAsync($"Moved project to {p.Status}", EntityType.Project, p.Id, p.Title, CurrentUserId);
        return Ok(await LoadDetail(id));
    }

    /// <summary>Quick edits from the card: next action, follow-up date, progress, lessons learned.</summary>
    [HttpPatch("{id:guid}/notes")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProjectDetailDto>> UpdateNotes(Guid id, [FromBody] UpdateNotesRequest r)
    {
        var p = await LoadForUpdate(id);
        if (p is null) return NotFound();

        if (r.NextAction is not null) p.NextAction = Clean(r.NextAction);
        if (r.Retrospective is not null) p.Retrospective = Clean(r.Retrospective);
        if (r.ProgressPercent.HasValue) p.ProgressPercent = Math.Clamp(r.ProgressPercent.Value, 0, 100);
        if (r.ClearNextContact) p.NextContactAt = null;
        else if (r.NextContactAt.HasValue) p.NextContactAt = ToUtc(r.NextContactAt);
        p.UpdatedAt = DateTime.UtcNow;
        SyncReminders(p);

        await db.SaveChangesAsync();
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

    // ── Payments ─────────────────────────────────────────────

    /// <summary>
    /// Records money actually received. Delivered orders move to Paid only when the
    /// payment covers the agreed price or is explicitly marked as final.
    /// </summary>
    [HttpPost("{id:guid}/payments")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProjectDetailDto>> AddPayment(Guid id, [FromBody] PaymentRequest r)
    {
        if (r.Amount <= 0) return BadRequest("Amount must be greater than zero.");
        var p = await LoadForUpdate(id);
        if (p is null) return NotFound();

        var date = ToUtc(r.Date) ?? DateTime.UtcNow;
        p.PaidAmount = (p.PaidAmount ?? 0) + r.Amount;

        string summary;
        if (r.IsPrepayment)
        {
            p.PrepaymentStatus = PrepaymentStatus.Received;
            p.PrepaymentAmount ??= r.Amount;
            summary = $"Prepayment received: {r.Amount.ToString("0.##", CultureInfo.InvariantCulture)} {p.Currency}";
        }
        else
        {
            summary = $"Payment received: {r.Amount.ToString("0.##", CultureInfo.InvariantCulture)} {p.Currency}";
            var covered = r.IsFinal || (p.AgreedPrice is { } price && p.PaidAmount >= price);
            if (covered && p.Status == ProjectStatus.Delivered)
            {
                p.PaidAt = date;
                ChangeStatus(p, ProjectStatus.Paid);
            }
        }

        Log(p, LogEntryType.Payment, summary, r.Note, date: date).Amount = r.Amount;
        p.UpdatedAt = DateTime.UtcNow;
        SyncReminders(p);

        await db.SaveChangesAsync();
        await activity.LogAsync("Recorded payment", EntityType.Project, p.Id, p.Title, CurrentUserId);
        return Ok(await LoadDetail(id));
    }

    // ── Questions to the client ──────────────────────────────

    [HttpPost("{id:guid}/questions")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProjectDetailDto>> AddQuestion(Guid id, [FromBody] QuestionRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Text)) return BadRequest("Question text is required.");
        var p = await db.Projects.FindAsync(id);
        if (p is null) return NotFound();

        db.ProjectQuestions.Add(new ProjectQuestion { ProjectId = id, Text = r.Text.Trim() });
        Log(p, LogEntryType.Question, $"Question: {r.Text.Trim()}");
        p.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return Ok(await LoadDetail(id));
    }

    [HttpPut("{id:guid}/questions/{questionId:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProjectDetailDto>> UpdateQuestion(Guid id, Guid questionId, [FromBody] UpdateQuestionRequest r)
    {
        var q = await db.ProjectQuestions.Include(x => x.Project)
            .FirstOrDefaultAsync(x => x.Id == questionId && x.ProjectId == id);
        if (q is null) return NotFound();
        if (r.Status == QuestionStatus.Answered && string.IsNullOrWhiteSpace(r.Answer ?? q.Answer))
            return BadRequest("Write the client's answer to mark the question as answered.");

        if (!string.IsNullOrWhiteSpace(r.Text)) q.Text = r.Text.Trim();
        if (r.Answer is not null) q.Answer = Clean(r.Answer);
        if (r.Status.HasValue && r.Status != q.Status)
        {
            q.Status = r.Status.Value;
            q.ResolvedAt = q.Status == QuestionStatus.Open ? null : DateTime.UtcNow;
            var text = q.Status switch
            {
                QuestionStatus.Answered => $"Answered: {q.Text}",
                QuestionStatus.Dropped => $"Question dropped: {q.Text}",
                _ => $"Question reopened: {q.Text}",
            };
            Log(q.Project, LogEntryType.Question, text, q.Status == QuestionStatus.Answered ? q.Answer : null);
        }
        q.Project.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return Ok(await LoadDetail(id));
    }

    [HttpDelete("{id:guid}/questions/{questionId:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProjectDetailDto>> DeleteQuestion(Guid id, Guid questionId)
    {
        var q = await db.ProjectQuestions.FirstOrDefaultAsync(x => x.Id == questionId && x.ProjectId == id);
        if (q is null) return NotFound();
        db.ProjectQuestions.Remove(q);
        await db.SaveChangesAsync();
        return Ok(await LoadDetail(id));
    }

    // ── Resources (links; never secrets) ─────────────────────

    [HttpPost("{id:guid}/resources")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProjectDetailDto>> AddResource(Guid id, [FromBody] ResourceRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Title)) return BadRequest("Title is required.");
        var secret = SecretGuard.Check(r.Title, r.Url, r.Note);
        if (secret is not null) return BadRequest(secret);
        if (!await db.Projects.AnyAsync(p => p.Id == id)) return NotFound();

        db.ProjectResources.Add(new ProjectResource
        {
            ProjectId = id,
            Kind = r.Kind,
            Title = r.Title.Trim(),
            Url = Clean(r.Url),
            Note = Clean(r.Note),
        });
        await db.SaveChangesAsync();
        return Ok(await LoadDetail(id));
    }

    [HttpDelete("{id:guid}/resources/{resourceId:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProjectDetailDto>> DeleteResource(Guid id, Guid resourceId)
    {
        var res = await db.ProjectResources.FirstOrDefaultAsync(x => x.Id == resourceId && x.ProjectId == id);
        if (res is null) return NotFound();
        db.ProjectResources.Remove(res);
        await db.SaveChangesAsync();
        return Ok(await LoadDetail(id));
    }

    // ── Estimate ─────────────────────────────────────────────

    [HttpPost("{id:guid}/estimate")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProjectDetailDto>> AddEstimateItem(Guid id, [FromBody] EstimateItemRequest r)
    {
        var p = await db.Projects.Include(x => x.EstimateItems).FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();
        if (p.IsEstimateLocked) return Conflict(Locked);
        if (string.IsNullOrWhiteSpace(r.Title) || r.Hours < 0 || r.Rate < 0)
            return BadRequest("Title, and non-negative hours and rate are required.");

        db.EstimateItems.Add(new EstimateItem
        {
            ProjectId = id,
            Title = r.Title.Trim(),
            Description = Clean(r.Description),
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
        if (item.Project.IsEstimateLocked) return Conflict(Locked);
        if (string.IsNullOrWhiteSpace(r.Title) || r.Hours < 0 || r.Rate < 0)
            return BadRequest("Title, and non-negative hours and rate are required.");

        item.Title = r.Title.Trim();
        item.Description = Clean(r.Description);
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
        if (item.Project.IsEstimateLocked) return Conflict(Locked);

        db.EstimateItems.Remove(item);
        await db.SaveChangesAsync();
        return Ok(await LoadDetail(id));
    }

    /// <summary>Client approved the estimate: lock it and fix the agreed price.</summary>
    [HttpPost("{id:guid}/estimate/approve")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProjectDetailDto>> ApproveEstimate(Guid id)
    {
        var p = await LoadForUpdate(id);
        if (p is null) return NotFound();
        if (p.EstimateItems.Count == 0) return BadRequest("Add at least one estimate line first.");

        var total = ProjectWorkflow.EstimateTotal(p);
        p.EstimateApprovedAt = DateTime.UtcNow;
        p.AgreedPrice ??= total;
        Log(p, LogEntryType.Note, $"Estimate approved: {p.EstimateItems.Sum(i => i.Hours):0.#} h, {total:0} {p.Currency}");
        if (p.Status is ProjectStatus.Found or ProjectStatus.Clarifying or ProjectStatus.BidSent)
            ChangeStatus(p, ProjectStatus.Agreed);
        p.UpdatedAt = DateTime.UtcNow;
        SyncReminders(p);

        await db.SaveChangesAsync();
        await activity.LogAsync("Approved estimate", EntityType.Project, p.Id, p.Title, CurrentUserId);
        return Ok(await LoadDetail(id));
    }

    /// <summary>Unlock the estimate (e.g. after a change request). Recorded in the journal.</summary>
    [HttpPost("{id:guid}/estimate/reopen")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProjectDetailDto>> ReopenEstimate(Guid id)
    {
        var p = await db.Projects.FindAsync(id);
        if (p is null) return NotFound();
        if (p.IsEstimateLocked)
        {
            p.EstimateApprovedAt = null;
            p.UpdatedAt = DateTime.UtcNow;
            Log(p, LogEntryType.Note, "Estimate reopened for changes");
            await db.SaveChangesAsync();
        }
        return Ok(await LoadDetail(id));
    }

    // ── Work timer ───────────────────────────────────────────

    /// <summary>The signed-in user's running timer, or 204 when none runs.</summary>
    [HttpGet("timer")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<WorkTimerDto>> GetTimer()
    {
        var timer = await db.WorkTimers.Include(t => t.Project).AsNoTracking()
            .FirstOrDefaultAsync(t => t.UserId == CurrentUserId);
        return timer is null ? NoContent() : Ok(new WorkTimerDto(timer.ProjectId, timer.Project.Title, timer.StartedAt));
    }

    /// <summary>Starts timing this order. A timer running on another order is stopped and logged first.</summary>
    [HttpPost("{id:guid}/timer/start")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<WorkTimerDto>> StartTimer(Guid id)
    {
        var project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
        if (project is null) return NotFound();

        var running = await db.WorkTimers.FirstOrDefaultAsync(t => t.UserId == CurrentUserId);
        if (running?.ProjectId == id) return Ok(new WorkTimerDto(id, project.Title, running.StartedAt));
        if (running is not null) await StopAndLog(running, null);

        var timer = new WorkTimer { UserId = CurrentUserId, ProjectId = id, StartedAt = DateTime.UtcNow };
        db.WorkTimers.Add(timer);
        await db.SaveChangesAsync();
        return Ok(new WorkTimerDto(id, project.Title, timer.StartedAt));
    }

    /// <summary>Stops the timer and writes the time into the order journal as a work report.</summary>
    [HttpPost("timer/stop")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<TimerStopResultDto>> StopTimer([FromBody] StopTimerRequest? r)
    {
        var running = await db.WorkTimers.FirstOrDefaultAsync(t => t.UserId == CurrentUserId);
        if (running is null) return NotFound("No timer is running.");
        var result = await StopAndLog(running, r?.Summary);
        await db.SaveChangesAsync();
        return Ok(result);
    }

    /// <summary>Discards the running timer without logging anything (started by mistake).</summary>
    [HttpDelete("timer")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> CancelTimer()
    {
        var running = await db.WorkTimers.FirstOrDefaultAsync(t => t.UserId == CurrentUserId);
        if (running is null) return NotFound("No timer is running.");
        db.WorkTimers.Remove(running);
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Removes the timer and, if it ran a minute or more, logs the time (caller saves).</summary>
    private async Task<TimerStopResultDto> StopAndLog(WorkTimer timer, string? summary)
    {
        var now = DateTime.UtcNow;
        var minutes = (int)Math.Floor((now - timer.StartedAt).TotalMinutes);
        db.WorkTimers.Remove(timer);
        if (minutes < 1) return new TimerStopResultDto(timer.ProjectId, 0, Logged: false);

        var hours = Math.Round(minutes / 60m, 2);
        var p = await LoadForUpdate(timer.ProjectId);
        if (p is null) return new TimerStopResultDto(timer.ProjectId, 0, Logged: false);

        var text = string.IsNullOrWhiteSpace(summary) ? $"Work session ({minutes} min, timer)" : summary.Trim();
        Log(p, LogEntryType.WorkReport, text, hours: hours, date: now);
        if (p.Status == ProjectStatus.Agreed) ChangeStatus(p, ProjectStatus.InProgress, now);
        p.UpdatedAt = now;
        SyncReminders(p);
        await activity.LogAsync($"Logged {hours:0.##} h with the timer", EntityType.Project, p.Id, p.Title, CurrentUserId);
        return new TimerStopResultDto(p.Id, hours, Logged: true);
    }

    // ── Journal ──────────────────────────────────────────────

    [HttpPost("{id:guid}/log")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProjectDetailDto>> AddLogEntry(Guid id, [FromBody] LogEntryRequest r)
    {
        var p = await LoadForUpdate(id);
        if (p is null) return NotFound();
        if (string.IsNullOrWhiteSpace(r.Summary)) return BadRequest("Summary is required.");
        if (r.Hours is < 0) return BadRequest("Hours cannot be negative.");
        if (r.Type is LogEntryType.StatusChange or LogEntryType.Payment)
            return BadRequest("This entry type is written automatically.");

        var progress = r.ProgressPercent.HasValue ? Math.Clamp(r.ProgressPercent.Value, 0, 100) : (int?)null;
        var date = ToUtc(r.Date) ?? DateTime.UtcNow;
        var entry = Log(p, r.Type, r.Summary.Trim(), Clean(r.Details), r.Hours ?? 0, date);
        entry.ProgressPercent = progress;

        if (progress.HasValue) p.ProgressPercent = progress.Value;
        if (r.Type == LogEntryType.WorkReport && p.Status == ProjectStatus.Agreed)
            ChangeStatus(p, ProjectStatus.InProgress, date);
        p.UpdatedAt = DateTime.UtcNow;
        SyncReminders(p);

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
        if (entry.Type is LogEntryType.StatusChange or LogEntryType.Payment)
            return BadRequest("History entries cannot be deleted.");
        db.ProjectLogEntries.Remove(entry);
        await db.SaveChangesAsync();
        return Ok(await LoadDetail(id));
    }

    // ── Helpers ──────────────────────────────────────────────

    private static string? Validate(SaveProjectRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Title)) return "Title is required.";
        if (r.HourlyRate < 0 || r.ClientBudget < 0 || r.ClientBudgetMax < 0 || r.AgreedPrice < 0
            || r.PrepaymentAmount < 0 || r.PlannedHours < 0)
            return "Amounts and hours cannot be negative.";
        if (r.ClientBudget.HasValue && r.ClientBudgetMax.HasValue && r.ClientBudgetMax < r.ClientBudget)
            return "Budget 'to' must be greater than or equal to 'from'.";
        if (r.Currency is { Length: > 0 } c && c.Trim().Length != 3) return "Currency must be a 3-letter code.";
        return SecretGuard.Check(r.ProjectUrl);
    }

    /// <summary>Copies all editable card fields from the form. Status is handled separately.</summary>
    private static void Apply(Project p, SaveProjectRequest r)
    {
        p.Title = r.Title.Trim();
        p.Requirements = Clean(r.Requirements);
        p.ExpectedResult = Clean(r.ExpectedResult);
        p.NextAction = Clean(r.NextAction);
        p.Platform = Clean(r.Platform);
        p.ProjectUrl = Clean(r.ProjectUrl);
        p.Technologies = Clean(r.Technologies);
        p.Currency = string.IsNullOrWhiteSpace(r.Currency) ? "ILS" : r.Currency.Trim().ToUpperInvariant();
        p.HourlyRate = r.HourlyRate ?? 0;
        p.ClientBudget = r.ClientBudget;
        p.ClientBudgetMax = r.ClientBudgetMax;
        p.AgreedPrice = r.AgreedPrice;
        p.PrepaymentStatus = r.PrepaymentStatus ?? PrepaymentStatus.None;
        p.PrepaymentAmount = r.PrepaymentAmount;
        p.PlannedHours = r.PlannedHours;
        p.ResponseDeadline = ToUtc(r.ResponseDeadline);
        p.NextContactAt = ToUtc(r.NextContactAt);
        p.StartDate = ToUtc(r.StartDate);
        p.DueDate = ToUtc(r.DueDate);
        p.ExpectedPaymentAt = ToUtc(r.ExpectedPaymentAt);
        p.LeadId = r.LeadId;
    }

    /// <summary>Changes status, sets its dates and writes the change into the project history.</summary>
    private void ChangeStatus(Project p, ProjectStatus status, DateTime? at = null)
    {
        if (p.Status == status) return;
        var old = p.Status;
        ProjectWorkflow.ApplyStatus(p, status, at ?? DateTime.UtcNow);
        Log(p, LogEntryType.StatusChange,
            $"Status: {ProjectMapper.StatusLabel(old)} → {ProjectMapper.StatusLabel(status)}");
    }

    private ProjectLogEntry Log(Project p, LogEntryType type, string summary, string? details = null,
        decimal hours = 0, DateTime? date = null)
    {
        var entry = new ProjectLogEntry
        {
            ProjectId = p.Id,
            Type = type,
            Date = date ?? DateTime.UtcNow,
            Summary = summary.Length > 500 ? summary[..497] + "…" : summary,
            Details = details,
            Hours = hours,
            CreatedById = CurrentUserId,
        };
        db.ProjectLogEntries.Add(entry);
        return entry;
    }

    private void SyncReminders(Project p)
    {
        var changes = ProjectWorkflow.SyncReminders(p, p.Reminders);
        db.Reminders.RemoveRange(changes.Removed);
        db.Reminders.AddRange(changes.Added);
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static DateTime? ToUtc(DateTime? d) => d.HasValue
        ? (d.Value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(d.Value, DateTimeKind.Utc) : d.Value.ToUniversalTime())
        : null;

    private async Task<ProjectDetailDto> LoadDetail(Guid id)
    {
        var p = await WithDetails().AsNoTracking().FirstAsync(x => x.Id == id);
        return ProjectMapper.ToDetail(p, DateTime.UtcNow);
    }
}
