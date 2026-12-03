namespace SmartCRM.Core.DTOs.Projects;

/// <summary>
/// Income by month. Money is never added up across currencies: every row belongs to one currency.
/// Months are calendar months in UTC, "yyyy-MM".
/// </summary>
public record IncomeReportDto(
    string FromMonth,
    string ToMonth,
    IReadOnlyList<string> Currencies,
    IReadOnlyList<MonthIncomeDto> Months,
    IReadOnlyList<OutstandingDto> Outstanding,
    IReadOnlyList<PaymentRowDto> Payments
);

/// <summary>One month in one currency. Hours are those logged on orders in that currency.</summary>
public record MonthIncomeDto(string Month, string Currency, decimal Received, int Payments, decimal Hours, int OrdersPaid);

/// <summary>Money still to come right now, per currency.</summary>
public record OutstandingDto(string Currency, decimal AwaitingPayment, int AwaitingOrders, decimal Overdue, int OverdueOrders);

public record PaymentRowDto(DateTime Date, Guid ProjectId, string ProjectTitle, string? Client, string Currency, decimal Amount, string Summary, string? Note);
