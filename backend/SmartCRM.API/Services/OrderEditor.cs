using System.Globalization;
using SmartCRM.API.Mapping;
using SmartCRM.Core.Domain;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Services;

/// <summary>
/// The rules for changing an order, shared by the site (ProjectsController) and the MCP tools: a stage change sets its
/// dates and goes into the order's journal, a payment adds to what is paid and may close a delivered order, reminders follow.
/// </summary>
public sealed class OrderEditor(AppDbContext db, string userId)
{
    /// <summary>Stage changes made so far, for the activity feed (written after saving).</summary>
    public List<ProjectStatus> Moves { get; } = [];

    /// <summary>Changes the stage, sets its dates and writes the change into the order's journal.</summary>
    public void ChangeStatus(Project p, ProjectStatus status, DateTime? at = null, string? details = null)
    {
        if (p.Status == status) return;
        var old = p.Status;
        ProjectWorkflow.ApplyStatus(p, status, at ?? DateTime.UtcNow);
        Log(p, LogEntryType.StatusChange, $"Status: {ProjectMapper.StatusLabel(old)} → {ProjectMapper.StatusLabel(status)}", details);
        Moves.Add(status);
    }

    public ProjectLogEntry Log(Project p, LogEntryType type, string summary, string? details = null, decimal hours = 0, DateTime? date = null)
    {
        var entry = new ProjectLogEntry
        {
            ProjectId = p.Id,
            Type = type,
            Date = date ?? DateTime.UtcNow,
            Summary = summary.Length > 500 ? summary[..497] + "…" : summary,
            Details = details,
            Hours = hours,
            CreatedById = userId,
        };
        db.ProjectLogEntries.Add(entry);
        return entry;
    }

    /// <summary>
    /// Records money actually received. A delivered order moves to Paid only when the payment covers the agreed price
    /// or is marked as final. Returns the journal line.
    /// </summary>
    public string AddPayment(Project p, decimal amount, DateTime date, string? note, bool isPrepayment, bool isFinal)
    {
        p.PaidAmount = (p.PaidAmount ?? 0) + amount;
        string summary;
        if (isPrepayment)
        {
            p.PrepaymentStatus = PrepaymentStatus.Received;
            p.PrepaymentAmount ??= amount;
            summary = $"Prepayment received: {amount.ToString("0.##", CultureInfo.InvariantCulture)} {p.Currency}";
        }
        else
        {
            summary = $"Payment received: {amount.ToString("0.##", CultureInfo.InvariantCulture)} {p.Currency}";
            var covered = isFinal || (p.AgreedPrice is { } price && p.PaidAmount >= price);
            if (covered && p.Status == ProjectStatus.Delivered)
            {
                p.PaidAt = date;
                ChangeStatus(p, ProjectStatus.Paid);
            }
        }
        Log(p, LogEntryType.Payment, summary, note, date: date).Amount = amount;
        return summary;
    }

    public void SyncReminders(Project p)
    {
        var changes = ProjectWorkflow.SyncReminders(p, p.Reminders);
        db.Reminders.RemoveRange(changes.Removed);
        db.Reminders.AddRange(changes.Added);
    }
}
