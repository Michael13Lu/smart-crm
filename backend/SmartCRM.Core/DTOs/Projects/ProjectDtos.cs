using SmartCRM.Core.DTOs.Deals;
using SmartCRM.Core.Entities;

namespace SmartCRM.Core.DTOs.Projects;

/// <summary>Numbers that show how the plan compares to reality.</summary>
public record ProjectMetricsDto(
    // Planned hours: estimate lines, or planned hours of a small order.
    decimal EstimateHours,
    decimal EstimateTotal,
    // Actual hours from work reports.
    decimal LoggedHours,
    // Actual hours as a share of planned hours, in percent.
    decimal? EstimateUsedPercent,
    // Finished work only (delivered / paid): (actual - planned) / planned, in percent.
    decimal? HoursVariancePercent,
    // Finished work only: price divided by actual hours.
    decimal? EffectiveHourlyRate,
    int ChangeRequests,
    int OpenQuestions
);

public record NearestDateDto(string Label, DateTime Date);

public record ProjectSummaryDto(
    Guid Id,
    string Title,
    string Status,
    string? Platform,
    string Currency,
    decimal? ClientBudget,
    decimal? ClientBudgetMax,
    decimal? AgreedPrice,
    decimal? PaidAmount,
    string? NextAction,
    int ProgressPercent,
    DateTime? DueDate,
    NearestDateDto? NearestDate,
    IEnumerable<string> MissingToStart,
    LeadSummaryDto? Lead,
    ProjectMetricsDto Metrics,
    DateTime CreatedAt,
    DateTime UpdatedAt
);

public record EstimateItemDto(
    Guid Id,
    string Title,
    string? Description,
    decimal Hours,
    decimal? Rate,
    decimal EffectiveRate,
    decimal Total,
    int SortOrder
);

public record LogEntryDto(
    Guid Id,
    string Type,
    DateTime Date,
    string Summary,
    string? Details,
    decimal Hours,
    int? ProgressPercent,
    string? CreatedBy,
    DateTime CreatedAt
);

public record QuestionDto(
    Guid Id,
    string Text,
    string Status,
    string? Answer,
    DateTime AskedAt,
    DateTime? ResolvedAt
);

public record ResourceDto(
    Guid Id,
    string Kind,
    string Title,
    string? Url,
    string? Note,
    DateTime CreatedAt
);

public record ReminderDto(
    Guid Id,
    string Kind,
    DateTime DueAt,
    DateTime RemindAt,
    string Status,
    // Derived: the reminder is showing now (RemindAt passed, not read).
    bool IsDue,
    // Derived: the date itself has passed.
    bool IsOverdue,
    DateTime? ReadAt,
    Guid ProjectId,
    string ProjectTitle
);

public record ProjectDetailDto(
    Guid Id,
    string Title,
    string? Requirements,
    string? ExpectedResult,
    string? NextAction,
    string Status,
    string? Platform,
    string? ProjectUrl,
    string? Technologies,
    string Currency,
    decimal HourlyRate,
    decimal? ClientBudget,
    decimal? ClientBudgetMax,
    decimal? AgreedPrice,
    string PrepaymentStatus,
    decimal? PrepaymentAmount,
    decimal? PaidAmount,
    decimal? PlannedHours,
    DateTime? EstimateApprovedAt,
    int ProgressPercent,
    DateTime? ResponseDeadline,
    DateTime? BidSentAt,
    DateTime? NextContactAt,
    DateTime? StartDate,
    DateTime? DueDate,
    DateTime? DeliveredAt,
    DateTime? ExpectedPaymentAt,
    DateTime? PaidAt,
    DateTime? CompletedAt,
    string? Retrospective,
    LeadSummaryDto? Lead,
    IEnumerable<string> MissingToStart,
    NearestDateDto? NearestDate,
    IEnumerable<EstimateItemDto> EstimateItems,
    IEnumerable<QuestionDto> Questions,
    IEnumerable<ResourceDto> Resources,
    IEnumerable<ReminderDto> Reminders,
    IEnumerable<LogEntryDto> LogEntries,
    ProjectMetricsDto Metrics,
    DateTime CreatedAt,
    DateTime UpdatedAt
);

/// <summary>Create, or replace all editable card fields (null clears a field).</summary>
public record SaveProjectRequest(
    string Title,
    string? Requirements,
    string? ExpectedResult,
    string? NextAction,
    ProjectStatus? Status,
    string? Platform,
    string? ProjectUrl,
    string? Technologies,
    string? Currency,
    decimal? HourlyRate,
    decimal? ClientBudget,
    decimal? ClientBudgetMax,
    decimal? AgreedPrice,
    PrepaymentStatus? PrepaymentStatus,
    decimal? PrepaymentAmount,
    decimal? PlannedHours,
    DateTime? ResponseDeadline,
    DateTime? NextContactAt,
    DateTime? StartDate,
    DateTime? DueDate,
    DateTime? ExpectedPaymentAt,
    Guid? LeadId
);

public record UpdateStatusRequest(ProjectStatus Status);

/// <summary>Quick edits from the card; only the fields that are sent are changed.</summary>
public record UpdateNotesRequest(
    string? NextAction,
    string? Retrospective,
    int? ProgressPercent,
    DateTime? NextContactAt,
    bool ClearNextContact = false
);

public record PaymentRequest(
    decimal Amount,
    DateTime? Date,
    string? Note,
    // Prepayment received before the work is delivered.
    bool IsPrepayment = false,
    // Marks the order as fully paid even if the amount differs from the agreed price.
    bool IsFinal = false
);

public record EstimateItemRequest(
    string Title,
    string? Description,
    decimal Hours,
    decimal? Rate,
    int? SortOrder
);

public record LogEntryRequest(
    LogEntryType Type,
    DateTime? Date,
    string Summary,
    string? Details,
    decimal? Hours,
    int? ProgressPercent
);

public record QuestionRequest(string Text);

public record UpdateQuestionRequest(string? Text, QuestionStatus? Status, string? Answer);

public record ResourceRequest(ResourceKind Kind, string Title, string? Url, string? Note);

public record AgendaItemDto(
    string Kind,
    string Title,
    string? Subtitle,
    DateTime? Date,
    bool IsOverdue,
    Guid? ProjectId,
    Guid? ReminderId,
    Guid? TaskId,
    Guid? VacancyId = null
);

/// <summary>"What to do now".</summary>
public record AgendaDto(
    IEnumerable<AgendaItemDto> Overdue,
    IEnumerable<AgendaItemDto> Today,
    IEnumerable<ProjectSummaryDto> AwaitingReply,
    IEnumerable<ProjectSummaryDto> AwaitingPayment
);

/// <summary>Aggregated numbers across projects, to see how accurate estimates are.</summary>
public record ProjectInsightsDto(
    int TotalProjects,
    int ActiveProjects,
    int CompletedProjects,
    int BidsSent,
    int BidsWon,
    int BidsLost,
    decimal? WinRatePercent,
    decimal? AvgHoursVariancePercent,
    /// <summary>Money is never summed across currencies: one row per currency in use.</summary>
    IReadOnlyList<CurrencyMoneyDto> Money
);

public record CurrencyMoneyDto(
    string Currency,
    decimal Received,
    decimal AwaitingPayment,
    decimal InProgress,
    decimal? AvgEffectiveHourlyRate
);

/// <summary>The signed-in user's running timer.</summary>
public record WorkTimerDto(Guid ProjectId, string ProjectTitle, DateTime StartedAt);

/// <summary>What the stopped timer wrote: hours are rounded to minutes; under a minute nothing is logged.</summary>
public record TimerStopResultDto(Guid ProjectId, decimal Hours, bool Logged);

public record StopTimerRequest(string? Summary);
