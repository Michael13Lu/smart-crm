namespace SmartCRM.Tests;

// Just the response fields the tests look at.
public record UserView(string Id, string Email, string FullName, string Role, bool IsActive, bool IsLockedOut);
public record ProjectView(Guid Id, string Title, string Status, string Currency, decimal? AgreedPrice, decimal? PaidAmount, DateTime? PaidAt, string PrepaymentStatus);
public record MoneyView(string Currency, decimal Received, decimal AwaitingPayment, decimal InProgress);
public record InsightsView(int TotalProjects, IReadOnlyList<MoneyView> Money);
