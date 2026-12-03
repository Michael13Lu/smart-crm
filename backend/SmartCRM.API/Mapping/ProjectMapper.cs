using SmartCRM.Core.Domain;
using SmartCRM.Core.DTOs.Deals;
using SmartCRM.Core.DTOs.Projects;
using SmartCRM.Core.Entities;

namespace SmartCRM.API.Mapping;

public static class ProjectMapper
{
    public static string StatusLabel(ProjectStatus s) => s switch
    {
        ProjectStatus.Found => "Found",
        ProjectStatus.Clarifying => "Clarifying",
        ProjectStatus.BidSent => "Bid sent / awaiting reply",
        ProjectStatus.Agreed => "Agreed",
        ProjectStatus.InProgress => "In progress",
        ProjectStatus.Delivered => "Delivered / awaiting payment",
        ProjectStatus.Paid => "Paid",
        ProjectStatus.Lost => "Lost / closed",
        _ => s.ToString(),
    };

    public static string ReminderTitle(ReminderKind kind, ProjectStatus status) => kind switch
    {
        ReminderKind.ResponseDeadline => "Send the proposal",
        ReminderKind.FollowUp => status == ProjectStatus.BidSent ? "No reply yet — follow up" : "Contact the client",
        ReminderKind.DeliveryDeadline => "Delivery deadline",
        ReminderKind.PaymentDue => "Payment expected",
        _ => kind.ToString(),
    };

    /// <summary>Price used for money totals: agreed price, else the estimate total.</summary>
    public static decimal Price(Project p) => p.AgreedPrice ?? ProjectWorkflow.EstimateTotal(p);

    public static ProjectMetricsDto Metrics(Project p)
    {
        var planned = ProjectWorkflow.PlannedHours(p);
        var actual = p.LogEntries.Sum(e => e.Hours);
        var price = Price(p);
        var done = p.IsWorkDone;
        return new ProjectMetricsDto(
            EstimateHours: planned,
            EstimateTotal: ProjectWorkflow.EstimateTotal(p),
            LoggedHours: actual,
            EstimateUsedPercent: planned == 0 ? null : Math.Round(actual / planned * 100, 0),
            HoursVariancePercent: !done || planned == 0 || actual == 0 ? null : Math.Round((actual - planned) / planned * 100, 1),
            EffectiveHourlyRate: !done || actual == 0 || price == 0 ? null : Math.Round(price / actual, 0),
            ChangeRequests: p.LogEntries.Count(e => e.Type == LogEntryType.ChangeRequest),
            OpenQuestions: p.Questions.Count(q => q.Status == QuestionStatus.Open));
    }

    private static LeadSummaryDto? LeadOf(Project p) =>
        p.Lead is null ? null : new LeadSummaryDto(p.Lead.Id, p.Lead.Name, p.Lead.Company);

    private static NearestDateDto? Nearest(Project p) =>
        ProjectWorkflow.NearestDate(p) is { } n ? new NearestDateDto(n.Label, n.Date) : null;

    public static ProjectSummaryDto ToSummary(Project p) => new(
        p.Id, p.Title, p.Status.ToString(), p.Platform, p.Currency, p.ClientBudget, p.ClientBudgetMax,
        p.AgreedPrice, p.PaidAmount, p.NextAction, p.ProgressPercent, p.DueDate, Nearest(p),
        ProjectWorkflow.MissingToStart(p), LeadOf(p), Metrics(p), p.CreatedAt, p.UpdatedAt);

    public static ReminderDto ToReminder(Reminder r, Project p, DateTime now) => new(
        r.Id, r.Kind.ToString(), r.DueAt, r.RemindAt, r.Status.ToString(),
        IsDue: r.Status == ReminderStatus.Scheduled && r.RemindAt <= now,
        IsOverdue: r.DueAt < now,
        r.ReadAt, p.Id, p.Title);

    public static ProjectDetailDto ToDetail(Project p, DateTime now) => new(
        p.Id, p.Title, p.Requirements, p.ExpectedResult, p.NextAction, p.Status.ToString(),
        p.Platform, p.ProjectUrl, p.Technologies, p.Currency, p.HourlyRate,
        p.ClientBudget, p.ClientBudgetMax, p.AgreedPrice, p.PrepaymentStatus.ToString(), p.PrepaymentAmount,
        p.PaidAmount, p.PlannedHours, p.EstimateApprovedAt, p.ProgressPercent,
        p.ResponseDeadline, p.BidSentAt, p.NextContactAt, p.StartDate, p.DueDate, p.DeliveredAt,
        p.ExpectedPaymentAt, p.PaidAt, p.CompletedAt, p.Retrospective, LeadOf(p),
        ProjectWorkflow.MissingToStart(p), Nearest(p),
        p.EstimateItems.OrderBy(i => i.SortOrder).Select(i =>
        {
            var rate = i.Rate ?? p.HourlyRate;
            return new EstimateItemDto(i.Id, i.Title, i.Description, i.Hours, i.Rate, rate, i.Hours * rate, i.SortOrder);
        }),
        p.Questions.OrderBy(q => q.Status == QuestionStatus.Open ? 0 : 1).ThenBy(q => q.AskedAt)
            .Select(q => new QuestionDto(q.Id, q.Text, q.Status.ToString(), q.Answer, q.AskedAt, q.ResolvedAt)),
        p.Resources.OrderBy(r => r.Kind).ThenBy(r => r.CreatedAt)
            .Select(r => new ResourceDto(r.Id, r.Kind.ToString(), r.Title, r.Url, r.Note, r.CreatedAt)),
        p.Reminders.OrderBy(r => r.DueAt).Select(r => ToReminder(r, p, now)),
        p.LogEntries.OrderByDescending(e => e.Date.Date).ThenByDescending(e => e.CreatedAt).Select(e =>
            new LogEntryDto(e.Id, e.Type.ToString(), e.Date, e.Summary, e.Details, e.Hours,
                e.ProgressPercent, e.CreatedBy?.FullName, e.CreatedAt)),
        Metrics(p), p.CreatedAt, p.UpdatedAt);
}
