using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Mapping;
using SmartCRM.Core.DTOs.Projects;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Controllers;

/// <summary>
/// In-app reminders (no external channel). A reminder is "due" once its RemindAt has passed
/// and it has not been read; reading it is the only state change the user makes.
/// Only reminders of the user's own orders.
/// </summary>
[ApiController]
[Route("api/reminders")]
[Authorize]
public class RemindersController(AppDbContext db) : ControllerBase
{
    private string CurrentUserId =>
        User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)
        ?? throw new UnauthorizedAccessException();

    /// <summary>Reminders showing now (due), or all upcoming ones with <c>?scope=all</c>.</summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<ReminderDto>>> Get([FromQuery] string? scope)
    {
        var now = DateTime.UtcNow;
        var query = db.Reminders.AsNoTracking().Include(r => r.Project)
            .Where(r => r.Project.OwnerId == CurrentUserId && r.Project.Status != ProjectStatus.Paid && r.Project.Status != ProjectStatus.Lost);
        if (!string.Equals(scope, "all", StringComparison.OrdinalIgnoreCase))
            query = query.Where(r => r.Status == ReminderStatus.Scheduled && r.RemindAt <= now);

        var list = await query.OrderBy(r => r.DueAt).ToListAsync();
        return Ok(list.Select(r => ProjectMapper.ToReminder(r, r.Project, now)));
    }

    [HttpPost("{id:guid}/read")]
    public async Task<ActionResult<ReminderDto>> MarkRead(Guid id)
    {
        var r = await db.Reminders.Include(x => x.Project).FirstOrDefaultAsync(x => x.Id == id && x.Project.OwnerId == CurrentUserId);
        if (r is null) return NotFound();
        if (r.Status != ReminderStatus.Read)
        {
            r.Status = ReminderStatus.Read;
            r.ReadAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        }
        return Ok(ProjectMapper.ToReminder(r, r.Project, DateTime.UtcNow));
    }
}
