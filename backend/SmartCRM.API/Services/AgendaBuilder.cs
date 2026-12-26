using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Mapping;
using SmartCRM.Core.DTOs.Projects;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Services;

/// <summary>"What to do now": shared by the Today page and the Telegram morning digest.</summary>
public static class AgendaBuilder
{
    /// <summary>The user's own orders only; tasks tied to someone else's order are left out.</summary>
    public static async Task<AgendaDto> BuildAsync(AppDbContext db, string userId, DateTime now, DateTime end)
    {
        // Read/unread is only about the bell notification. The work is still pending until the date
        // moves or the status changes (which rewrites or removes the reminder), so both count here.
        var reminders = await db.Reminders.AsNoTracking()
            .Include(r => r.Project)
            .Where(r => r.RemindAt <= end && r.Project.OwnerId == userId
                        && r.Project.Status != ProjectStatus.Paid && r.Project.Status != ProjectStatus.Lost)
            .OrderBy(r => r.DueAt)
            .ToListAsync();

        var tasks = await db.Tasks.AsNoTracking()
            .Include(t => t.RelatedProject)
            .Where(t => t.Status != Core.Entities.TaskStatus.Done && t.DueDate != null && t.DueDate <= end
                        && (t.RelatedProjectId == null || t.RelatedProject!.OwnerId == userId))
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
                Subtitle: t.RelatedProject?.Title ?? t.Priority.ToString() + " priority",
                Date: t.DueDate,
                IsOverdue: t.DueDate < now,
                ProjectId: t.RelatedProjectId,
                ReminderId: null,
                TaskId: t.Id)))
            .Concat(await VacancyReminders.ForAsync(db, userId, now))
            .OrderBy(i => i.Date)
            .ToList();

        var waiting = await db.Projects.AsNoTracking()
            .Include(p => p.Lead)
            .Include(p => p.EstimateItems)
            .Include(p => p.Questions)
            .Include(p => p.Resources)
            .Include(p => p.Reminders)
            .Include(p => p.LogEntries).ThenInclude(e => e.CreatedBy)
            .AsSplitQuery()
            .Where(p => p.OwnerId == userId && (p.Status == ProjectStatus.BidSent || p.Status == ProjectStatus.Delivered))
            .ToListAsync();

        return new AgendaDto(
            Overdue: items.Where(i => i.IsOverdue).ToList(),
            Today: items.Where(i => !i.IsOverdue).ToList(),
            AwaitingReply: waiting.Where(p => p.Status == ProjectStatus.BidSent)
                                  .OrderBy(p => p.NextContactAt ?? p.BidSentAt).Select(ProjectMapper.ToSummary).ToList(),
            AwaitingPayment: waiting.Where(p => p.Status == ProjectStatus.Delivered)
                                    .OrderBy(p => p.ExpectedPaymentAt ?? p.DeliveredAt).Select(ProjectMapper.ToSummary).ToList());
    }
}
