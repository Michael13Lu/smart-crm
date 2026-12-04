using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Mapping;
using SmartCRM.Core.DTOs.Projects;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Services;

/// <summary>"What to do now": shared by the Today page and the Telegram morning digest.</summary>
public static class AgendaBuilder
{
    public static async Task<AgendaDto> BuildAsync(AppDbContext db, DateTime now, DateTime end)
    {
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

        var waiting = await db.Projects.AsNoTracking()
            .Include(p => p.Lead)
            .Include(p => p.EstimateItems)
            .Include(p => p.Questions)
            .Include(p => p.Resources)
            .Include(p => p.Reminders)
            .Include(p => p.LogEntries).ThenInclude(e => e.CreatedBy)
            .AsSplitQuery()
            .Where(p => p.Status == ProjectStatus.BidSent || p.Status == ProjectStatus.Delivered)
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
