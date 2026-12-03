namespace SmartCRM.Tests;

// Just the response fields the tests look at.
public record UserView(string Id, string Email, string FullName, string Role, bool IsActive, bool IsLockedOut);
public record ProjectView(Guid Id, string Title, string Status, string Currency, decimal? AgreedPrice, decimal? PaidAmount, DateTime? PaidAt, string PrepaymentStatus,
    MetricsView? Metrics = null, IReadOnlyList<LogView>? LogEntries = null);
public record MetricsView(decimal LoggedHours);
public record LogView(string Type, string Summary, decimal Hours);
public record TimerView(Guid ProjectId, string ProjectTitle, DateTime StartedAt);
public record TimerStopView(Guid ProjectId, decimal Hours, bool Logged);
public record MoneyView(string Currency, decimal Received, decimal AwaitingPayment, decimal InProgress);
public record InsightsView(int TotalProjects, IReadOnlyList<MoneyView> Money);
