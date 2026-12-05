namespace SmartCRM.Core.Entities;

/// <summary>
/// Google Places requests made on one day (UTC). The CRM's own guard on top of the quota set in Google Cloud,
/// so a search never runs past the free monthly allowance.
/// </summary>
public class PlacesUsage
{
    public DateOnly Day { get; set; }
    public int Requests { get; set; }
}

/// <summary>Google search limits and reminders (a single row), changed in Settings.</summary>
public class PlacesSettings
{
    public const int SingletonId = 1;
    /// <summary>Google's free "Text Search Pro" requests per month; the monthly limit can never be set above it.</summary>
    public const int GoogleFreePerMonth = 5000;
    /// <summary>Price per 1,000 requests above the free allowance (USD, first tier), for the estimate only.</summary>
    public const decimal PricePer1000Usd = 32m;
    /// <summary>5,000 / 31 days, rounded down, with a margin.</summary>
    public const int DefaultDailyLimit = 150;
    public const int DefaultMonthlyLimit = 4500;

    public int Id { get; set; } = SingletonId;
    public int DailyLimit { get; set; } = DefaultDailyLimit;
    public int MonthlyLimit { get; set; } = DefaultMonthlyLimit;
    /// <summary>When Google's Free Trial ends: the morning digest reminds 14 days before, since the search stops then.</summary>
    public DateOnly? TrialEndsOn { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
