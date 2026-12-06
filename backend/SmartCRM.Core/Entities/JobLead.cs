namespace SmartCRM.Core.Entities;

/// <summary>What the user decided about a listing found by the client search.</summary>
public enum JobLeadStatus
{
    New,          // just found, not looked at yet
    Interesting,  // worth a bid, to look at closer
    Applied,      // bid sent on the platform
    Skipped       // not for us
}

/// <summary>
/// A project listing found on a freelance platform by the automatic client search.
/// Becomes an order (Project in "Found") only when the user decides so.
/// </summary>
public class JobLead
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Platform name, e.g. "Freelancer.com".</summary>
    public string Source { get; set; } = string.Empty;
    /// <summary>The listing's id on the platform (unique per source).</summary>
    public string ExternalId { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    /// <summary>Platform skills of the listing, comma separated.</summary>
    public string? Skills { get; set; }

    /// <summary>"fixed" or "hourly".</summary>
    public string BudgetType { get; set; } = "fixed";
    public decimal? BudgetMin { get; set; }
    public decimal? BudgetMax { get; set; }
    public string Currency { get; set; } = "USD";
    /// <summary>Upper budget (or the only one) converted to USD with the platform's rate.</summary>
    public decimal? BudgetUsd { get; set; }

    /// <summary>Null where the platform does not show bids (job boards).</summary>
    public int? BidCount { get; set; }
    public decimal? AverageBid { get; set; }

    public DateTime PostedAt { get; set; }
    public DateTime FoundAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>0–100: how well the listing matches the search settings.</summary>
    public int Score { get; set; }
    /// <summary>Why it scored like that, "; " separated (shown to the user).</summary>
    public string? ScoreReasons { get; set; }

    public JobLeadStatus Status { get; set; } = JobLeadStatus.New;
    /// <summary>Set when the Telegram alert went out, so it is never sent twice.</summary>
    public DateTime? NotifiedAt { get; set; }

    /// <summary>The order created from this listing.</summary>
    public Guid? ProjectId { get; set; }
    public Project? Project { get; set; }
}

/// <summary>Client search settings (a single row). Lists are stored one item per line.</summary>
public class LeadSearchSettings
{
    public const int SingletonId = 1;

    public int Id { get; set; } = SingletonId;
    public bool Enabled { get; set; } = true;

    /// <summary>Platform skill names to search in (Freelancer.com names, e.g. "C# Programming").</summary>
    public string Skills { get; set; } = string.Join('\n',
        ".NET", "C# Programming", "ASP.NET", "React.js", "Next.js", "PostgreSQL", "SQL", "Microsoft Access",
        "Excel VBA", "Google Sheets", "Python", "API Development", "CRM", "Full Stack Development");

    /// <summary>Words that raise the score when found in the title or description.</summary>
    public string Keywords { get; set; } = string.Join('\n',
        "c#", ".net", "asp.net", "next.js", "react", "access", "excel", "google sheets", "crm", "dashboard",
        "automation", "api", "postgres", "sql server", "dynamics");

    /// <summary>Listings with these words are dropped (sales jobs, commission…). Where the worker must be is checked apart.</summary>
    public string StopWords { get; set; } = string.Join('\n',
        "commission", "sales partner", "lead generation", "cold call", "telemarketing", "only indian", "india only",
        "homework", "assignment", "thesis", "exam", "tutor", "crypto", "casino", "gambling", "trading bot",
        "unpaid", "free test", "data entry", "virtual assistant", "typing", "appointment setting");

    public decimal MinBudgetUsd { get; set; } = 80;
    public decimal MinHourlyUsd { get; set; } = 15;
    public int MaxBids { get; set; } = 40;
    public int MaxAgeHours { get; set; } = 48;

    public bool NotifyTelegram { get; set; } = true;
    /// <summary>A Telegram alert goes out for new listings scoring at least this.</summary>
    public int NotifyMinScore { get; set; } = 60;

    public DateTime? LastRunAt { get; set; }
    public string? LastRunSummary { get; set; }
    public string? LastError { get; set; }
}
