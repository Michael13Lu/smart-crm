namespace SmartCRM.Tests;

// Just the response fields the tests look at.
public record UserView(string Id, string Email, string FullName, string Role, bool IsActive, bool IsLockedOut);
public record ProjectView(Guid Id, string Title, string Status, string Currency, decimal? AgreedPrice, decimal? PaidAmount, DateTime? PaidAt, string PrepaymentStatus,
    MetricsView? Metrics = null, IReadOnlyList<LogView>? LogEntries = null, string? NextAction = null);
public record ActivityView(Guid EntityId, string Action);
public record MetricsView(decimal LoggedHours);
public record LogView(string Type, string Summary, decimal Hours);
public record TimerView(Guid ProjectId, string ProjectTitle, DateTime StartedAt);
public record TimerStopView(Guid ProjectId, decimal Hours, bool Logged);
public record MoneyView(string Currency, decimal Received, decimal AwaitingPayment, decimal InProgress);
public record InsightsView(int TotalProjects, IReadOnlyList<MoneyView> Money);
public record MonthIncomeView(string Month, string Currency, decimal Received, int Payments, decimal Hours, int OrdersPaid);
public record OutstandingView(string Currency, decimal AwaitingPayment, int AwaitingOrders, decimal Overdue, int OverdueOrders);
public record PaymentRowView(DateTime Date, Guid ProjectId, string ProjectTitle, string Currency, decimal Amount, string Summary, string? Note);
public record IncomeReportView(string FromMonth, string ToMonth, IReadOnlyList<string> Currencies,
    IReadOnlyList<MonthIncomeView> Months, IReadOnlyList<OutstandingView> Outstanding, IReadOnlyList<PaymentRowView> Payments);
public record AgendaItemView(string Kind, string Title, Guid? ProjectId, Guid? ReminderId, bool IsOverdue);
public record AgendaView(IReadOnlyList<AgendaItemView> Overdue, IReadOnlyList<AgendaItemView> Today);
public record TaskRelatedView(Guid Id, string Name);
public record TaskView(Guid Id, string Title, string Status, TaskRelatedView? RelatedProject);
