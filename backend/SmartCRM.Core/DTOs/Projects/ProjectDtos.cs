using SmartCRM.Core.DTOs.Deals;
using SmartCRM.Core.Entities;

namespace SmartCRM.Core.DTOs.Projects;

/// <summary>Numbers that show how the estimate compares to reality.</summary>
public record ProjectMetricsDto(
    decimal EstimateHours,
    decimal EstimateTotal,
    decimal LoggedHours,
    // Logged hours as a share of estimated hours, in percent (budget burn).
    decimal? EstimateUsedPercent,
    // Completed projects only: (logged - estimated) / estimated, in percent.
    decimal? HoursVariancePercent,
    // Completed projects only: agreed price divided by logged hours.
    decimal? EffectiveHourlyRate,
    int ChangeRequests
);

public record ProjectSummaryDto(
    Guid Id,
    string Title,
    string Status,
    string? Platform,
    string Currency,
    decimal? ClientBudget,
    decimal? AgreedPrice,
    int ProgressPercent,
    DateTime? DueDate,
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

public record ProjectDetailDto(
    Guid Id,
    string Title,
    string? Requirements,
    string Status,
    string? Platform,
    string? ProjectUrl,
    string Currency,
    decimal HourlyRate,
    decimal? ClientBudget,
    decimal? AgreedPrice,
    DateTime? EstimateApprovedAt,
    int ProgressPercent,
    DateTime? StartDate,
    DateTime? DueDate,
    DateTime? CompletedAt,
    string? Retrospective,
    LeadSummaryDto? Lead,
    IEnumerable<EstimateItemDto> EstimateItems,
    IEnumerable<LogEntryDto> LogEntries,
    ProjectMetricsDto Metrics,
    DateTime CreatedAt,
    DateTime UpdatedAt
);

public record CreateProjectRequest(
    string Title,
    string? Requirements,
    ProjectStatus? Status,
    string? Platform,
    string? ProjectUrl,
    string? Currency,
    decimal? HourlyRate,
    decimal? ClientBudget,
    decimal? AgreedPrice,
    DateTime? StartDate,
    DateTime? DueDate,
    Guid? LeadId
);

public record UpdateProjectRequest(
    string? Title,
    string? Requirements,
    ProjectStatus? Status,
    string? Platform,
    string? ProjectUrl,
    string? Currency,
    decimal? HourlyRate,
    decimal? ClientBudget,
    decimal? AgreedPrice,
    int? ProgressPercent,
    DateTime? StartDate,
    DateTime? DueDate,
    string? Retrospective,
    Guid? LeadId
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

/// <summary>Aggregated numbers across finished projects, to see how accurate estimates are.</summary>
public record ProjectInsightsDto(
    int TotalProjects,
    int ActiveProjects,
    int CompletedProjects,
    int BidsSent,
    int BidsWon,
    int BidsLost,
    decimal? WinRatePercent,
    decimal? AvgHoursVariancePercent,
    decimal? AvgEffectiveHourlyRate,
    decimal RevenueCompleted,
    decimal RevenueInProgress
);
