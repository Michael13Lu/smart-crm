namespace SmartCRM.Core.Entities;

/// <summary>What the user decided about a listing found by the client search.</summary>
public enum JobLeadStatus
{
    New,          // just found, not looked at yet
    Interesting,  // worth a bid, to look at closer
    Applied,      // bid sent on the platform
    Skipped       // not for us
}

/// <summary>What the platform now shows for a listing the user follows (applied to, or made an order from).</summary>
public enum ListingState
{
    Open,     // still on the platform and taking bids
    Closed,   // the client closed it or chose a freelancer
    Removed   // gone from the platform, the bids with it
}

/// <summary>
/// A project listing found on a freelance platform by the automatic client search, or read from the
/// user's own job-alert mailbox. Every user has their own listings (scored by their own settings).
/// Becomes an order (Project in "Found") only when the user decides so.
/// </summary>
public class JobLead
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Whose listing this is: only this user sees it.</summary>
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser? User { get; set; }

    /// <summary>Platform name, e.g. "Freelancer.com".</summary>
    public string Source { get; set; } = string.Empty;
    /// <summary>The listing's id on the platform (unique per user and source).</summary>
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

    /// <summary>The full listing text the user pasted from the platform page (an email has only its start).</summary>
    public string? FullText { get; set; }
    /// <summary>The last "check the order" analysis by a language model, as JSON; null until asked.</summary>
    public string? Analysis { get; set; }
    public DateTime? AnalyzedAt { get; set; }
    /// <summary>The last letter to the client with questions, drafted by a language model on the user's click, as JSON.</summary>
    public string? Letter { get; set; }
    public DateTime? LetterAt { get; set; }

    /// <summary>
    /// What the platform showed at the last check (only listings the user follows are checked, where the platform
    /// allows it); <see cref="ListingChangedAt"/>: when it stopped being open. Null: not checked.
    /// </summary>
    public ListingState? ListingState { get; set; }
    public DateTime? ListingChangedAt { get; set; }

    /// <summary>The order created from this listing.</summary>
    public Guid? ProjectId { get; set; }
    public Project? Project { get; set; }
}

/// <summary>One user's client search settings. Lists are stored one item per line.</summary>
public class LeadSearchSettings
{
    /// <summary>Whose settings these are (one row per user, made on the first visit to Find work).</summary>
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser? User { get; set; }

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

    /// <summary>"Check the order": the provider of the main model ("groq", "gemini"); null = Groq.</summary>
    public string? AnalysisProvider { get; set; }
    /// <summary>The model asked first (an id of <see cref="AnalysisProvider"/>); null = the provider's default.</summary>
    public string? AnalysisModel { get; set; }
    /// <summary>When the first model is out of its free limit or fails, ask another one.</summary>
    public bool AnalysisUseFallback { get; set; } = true;
    /// <summary>The provider of the fallback model; null = the main model's provider.</summary>
    public string? AnalysisFallbackProvider { get; set; }
    /// <summary>The model asked then; null = chosen automatically.</summary>
    public string? AnalysisFallbackModel { get; set; }
    /// <summary>The language of the check: "ru", "en" or "he"; null = Russian.</summary>
    public string? AnalysisLanguage { get; set; }

    public DateTime? LastRunAt { get; set; }
    public string? LastRunSummary { get; set; }
    public string? LastError { get; set; }
}

/// <summary>
/// The user's own mailbox for job-alert emails from the platforms (Guru, PeoplePerHour, Upwork…).
/// The app password is stored encrypted with a key that lives only in the server's environment;
/// it is never sent back to the browser. The mailbox is opened read-only: nothing is marked, moved or deleted.
/// </summary>
public class JobMailbox
{
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser? User { get; set; }

    public string Address { get; set; } = string.Empty;
    /// <summary>The app password, encrypted (nonce + tag + cipher, base64).</summary>
    public string PasswordCipher { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;

    /// <summary>The last message read (IMAP UID) and the folder's UIDVALIDITY it belongs to.</summary>
    public long? LastUid { get; set; }
    public long? UidValidity { get; set; }
    /// <summary>
    /// The version of the email reader that last read this mailbox. A newer reader reads the recent emails again,
    /// so a fix reaches alerts already read. Kept apart from LastUid: an older server still running during a
    /// deploy moves LastUid on but never this, so the new one still reads them again.
    /// </summary>
    public int ReaderVersion { get; set; }

    public DateTime? LastCheckedAt { get; set; }
    public string? LastResult { get; set; }
    public string? LastError { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
