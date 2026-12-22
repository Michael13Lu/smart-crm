using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Services;

/// <summary>
/// Entries the system writes into a business's communication log, and what a refusal closes.
/// Shared by the web pages and the MCP server, so a refusal does the same whoever writes it down.
/// </summary>
public static class ProspectLog
{
    public static void AddSystemEntry(AppDbContext db, Guid prospectId, ContactKind kind, string text, DateTime now,
        string? userId, string userName, Guid? meetingId = null) =>
        db.ProspectContacts.Add(new ProspectContact
        {
            ProspectId = prospectId, Kind = kind, Text = text.Length > 2000 ? text[..2000] : text, OccurredAt = now, Automatic = true,
            MeetingId = meetingId, CreatedById = userId, CreatedByName = userName,
        });

    /// <summary>
    /// After a refusal nothing may remind me to write to them: planned meetings are cancelled, and the open
    /// next-step tasks from earlier meetings are closed (tasks have no "cancelled" state, so: done, with a note).
    /// </summary>
    public static async Task CancelOpenMeetingsAsync(AppDbContext db, Prospect p, string reason, DateTime now, string? userId, string userName)
    {
        var open = await db.ProspectMeetings.Where(m => m.ProspectId == p.Id && m.State == MeetingState.Scheduled).ToListAsync();
        foreach (var m in open)
        {
            m.State = MeetingState.Cancelled;
            m.UpdatedAt = now;
            AddSystemEntry(db, p.Id, ContactKind.Meeting, $"Meeting cancelled ({When(m.StartsAt)}): {reason}", now, userId, userName, m.Id);
        }

        var taskIds = await db.ProspectMeetings.Where(m => m.ProspectId == p.Id && m.NextStepTaskId != null)
            .Select(m => m.NextStepTaskId!.Value).ToListAsync();
        if (taskIds.Count == 0) return;
        var tasks = await db.Tasks.Where(t => taskIds.Contains(t.Id) && t.Status != Core.Entities.TaskStatus.Done).ToListAsync();
        foreach (var t in tasks)
        {
            t.Status = Core.Entities.TaskStatus.Done;
            t.Description = (t.Description is null ? "" : t.Description + "\n") + $"Closed {When(now)}: {reason}";
            t.UpdatedAt = now;
            AddSystemEntry(db, p.Id, ContactKind.Note, $"Task closed: {t.Title}", now, userId, userName);
        }
    }

    public static string When(DateTime utc) => IsraelTime.ToLocal(utc).ToString("ddd d MMM HH:mm", CultureInfo.InvariantCulture);
}
