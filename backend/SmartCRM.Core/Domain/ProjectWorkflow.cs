using SmartCRM.Core.Entities;

namespace SmartCRM.Core.Domain;

/// <summary>Pure rules of the order lifecycle: status side effects, reminders, readiness.</summary>
public static class ProjectWorkflow
{
    /// <summary>Default wait for a client's answer when no next-contact date is set.</summary>
    public static readonly TimeSpan DefaultReplyWait = TimeSpan.FromDays(3);
    /// <summary>Default payment term after delivery when no expected payment date is set.</summary>
    public static readonly TimeSpan DefaultPaymentTerm = TimeSpan.FromDays(7);

    public static readonly ProjectStatus[] WonStatuses =
        [ProjectStatus.Agreed, ProjectStatus.InProgress, ProjectStatus.Delivered, ProjectStatus.Paid];

    /// <summary>Sets the status and records the dates that belong to it. Never invents money.</summary>
    public static void ApplyStatus(Project p, ProjectStatus status, DateTime now)
    {
        p.Status = status;
        switch (status)
        {
            case ProjectStatus.BidSent:
                p.BidSentAt ??= now;
                break;
            case ProjectStatus.InProgress:
                p.StartDate ??= now;
                break;
            case ProjectStatus.Delivered:
                p.DeliveredAt ??= now;
                p.ProgressPercent = 100;
                break;
            case ProjectStatus.Paid:
                p.DeliveredAt ??= now;
                p.PaidAt ??= now;
                p.ProgressPercent = 100;
                break;
        }

        p.CompletedAt = p.IsClosed ? p.CompletedAt ?? now : null;
        // A closed order has nothing left to do: an old "next action" would only mislead.
        if (p.IsClosed) p.NextAction = null;
    }

    public record DesiredReminder(ReminderKind Kind, DateTime DueAt, DateTime RemindAt);

    /// <summary>Which reminders should exist for the project right now (at most one per kind).</summary>
    public static IReadOnlyList<DesiredReminder> DesiredReminders(Project p)
    {
        var list = new List<DesiredReminder>();
        if (p.IsClosed) return list;

        if (p.ResponseDeadline is { } respond &&
            p.Status is ProjectStatus.Found or ProjectStatus.Clarifying)
            list.Add(new(ReminderKind.ResponseDeadline, respond, respond.AddDays(-1)));

        // Follow-up: explicit next contact, or "no answer" N days after the bid was sent.
        DateTime? followUp = p.NextContactAt;
        if (followUp is null && p.Status == ProjectStatus.BidSent && p.BidSentAt is { } sent)
            followUp = sent + DefaultReplyWait;
        if (followUp is { } contact)
            list.Add(new(ReminderKind.FollowUp, contact, contact));

        if (p.DueDate is { } due && p.Status is ProjectStatus.Agreed or ProjectStatus.InProgress)
            list.Add(new(ReminderKind.DeliveryDeadline, due, due.AddDays(-2)));

        if (p.Status == ProjectStatus.Delivered)
        {
            var pay = p.ExpectedPaymentAt ?? (p.DeliveredAt ?? DateTime.UtcNow) + DefaultPaymentTerm;
            list.Add(new(ReminderKind.PaymentDue, pay, pay));
        }

        return list;
    }

    public record ReminderChanges(List<Reminder> Added, List<Reminder> Removed);

    /// <summary>
    /// Brings <paramref name="existing"/> in line with the project's dates. Idempotent:
    /// running it twice changes nothing; moving a date updates the same reminder
    /// (and makes it unread again) instead of adding a second one.
    /// </summary>
    public static ReminderChanges SyncReminders(Project p, ICollection<Reminder> existing)
    {
        var desired = DesiredReminders(p).ToDictionary(d => d.Kind);
        var added = new List<Reminder>();
        var removed = new List<Reminder>();

        foreach (var r in existing.ToList())
        {
            // Not needed any more, or a stray duplicate of a kind already handled above.
            if (!desired.TryGetValue(r.Kind, out var d))
            {
                removed.Add(r);
                continue;
            }
            if (r.DueAt != d.DueAt || r.RemindAt != d.RemindAt)
            {
                r.DueAt = d.DueAt;
                r.RemindAt = d.RemindAt;
                r.Status = ReminderStatus.Scheduled;
                r.ReadAt = null;
            }
            desired.Remove(r.Kind);
        }

        foreach (var d in desired.Values)
            added.Add(new Reminder { ProjectId = p.Id, Kind = d.Kind, DueAt = d.DueAt, RemindAt = d.RemindAt });

        return new(added, removed);
    }

    /// <summary>What is still missing before work can start. Empty once the work has started.</summary>
    public static IReadOnlyList<string> MissingToStart(Project p)
    {
        if (p.Status is ProjectStatus.InProgress or ProjectStatus.Delivered or ProjectStatus.Paid or ProjectStatus.Lost)
            return [];

        var missing = new List<string>();
        var open = p.Questions.Count(q => q.Status == QuestionStatus.Open);
        if (open > 0) missing.Add(open == 1 ? "1 open question" : $"{open} open questions");
        if (string.IsNullOrWhiteSpace(p.Requirements)) missing.Add("requirements");
        if (string.IsNullOrWhiteSpace(p.ExpectedResult)) missing.Add("expected result");
        if (p.AgreedPrice is null) missing.Add("agreed price");
        if (p.DueDate is null) missing.Add("delivery deadline");
        return missing;
    }

    /// <summary>Planned hours: estimate lines if any, otherwise the planned hours of a small order.</summary>
    public static decimal PlannedHours(Project p) =>
        p.EstimateItems.Count > 0 ? p.EstimateItems.Sum(i => i.Hours) : p.PlannedHours ?? 0;

    public static decimal EstimateTotal(Project p) =>
        p.EstimateItems.Sum(i => i.Hours * (i.Rate ?? p.HourlyRate));

    /// <summary>The nearest upcoming (or overdue) date that matters for the current status.</summary>
    public static (string Label, DateTime Date)? NearestDate(Project p)
    {
        (string, DateTime?)[] candidates = p.Status switch
        {
            ProjectStatus.Found or ProjectStatus.Clarifying => [("Respond by", p.ResponseDeadline), ("Next contact", p.NextContactAt)],
            ProjectStatus.BidSent => [("Follow up", p.NextContactAt ?? p.BidSentAt + DefaultReplyWait)],
            ProjectStatus.Agreed or ProjectStatus.InProgress => [("Deadline", p.DueDate), ("Next contact", p.NextContactAt)],
            ProjectStatus.Delivered => [("Payment", p.ExpectedPaymentAt ?? p.DeliveredAt + DefaultPaymentTerm)],
            _ => [],
        };
        var best = candidates.Where(c => c.Item2.HasValue).OrderBy(c => c.Item2).FirstOrDefault();
        return best.Item2 is { } date ? (best.Item1, date) : null;
    }
}
