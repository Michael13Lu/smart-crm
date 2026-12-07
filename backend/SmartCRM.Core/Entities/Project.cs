namespace SmartCRM.Core.Entities;

/// <summary>
/// Lifecycle of a client order, from the listing to the money.
/// Delivery and payment are separate steps on purpose.
/// </summary>
public enum ProjectStatus
{
    Found,        // listing found, nothing sent yet
    Clarifying,   // reading the brief / asking questions before bidding
    BidSent,      // proposal sent, waiting for the client's answer
    Agreed,       // scope and price agreed, work not started
    InProgress,
    Delivered,    // work handed over, waiting for payment
    Paid,         // money received
    Lost          // declined / closed without a deal
}

public enum PrepaymentStatus
{
    None,       // no prepayment or reserve agreed
    Requested,  // asked the client for prepayment / escrow
    Reserved,   // money reserved on the platform (escrow / milestone funded)
    Received    // prepayment actually received
}

/// <summary>A client order: what was asked, what is open, dates, money and the work log.</summary>
public class Project
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Whose order this is: only this user sees it (and its reminders, journal and money).</summary>
    public string OwnerId { get; set; } = string.Empty;
    public ApplicationUser? Owner { get; set; }
    public string Title { get; set; } = string.Empty;

    /// <summary>Client requirements (the brief as agreed).</summary>
    public string? Requirements { get; set; }

    /// <summary>What the client expects to receive at the end.</summary>
    public string? ExpectedResult { get; set; }

    /// <summary>The single next step to move this order forward.</summary>
    public string? NextAction { get; set; }

    public ProjectStatus Status { get; set; } = ProjectStatus.Found;

    /// <summary>Where the order came from: XPlace, Upwork, referral, direct…</summary>
    public string? Platform { get; set; }
    public string? ProjectUrl { get; set; }

    /// <summary>Technologies used (free text, e.g. "Next.js, Google Apps Script").</summary>
    public string? Technologies { get; set; }

    // ── Money ─────────────────────────────────────────────────
    public string Currency { get; set; } = "ILS";
    public decimal HourlyRate { get; set; }

    /// <summary>Budget from the listing ("from" part of a range, or the single value).</summary>
    public decimal? ClientBudget { get; set; }
    /// <summary>Upper bound when the listing gives a range.</summary>
    public decimal? ClientBudgetMax { get; set; }

    /// <summary>Final price agreed with the client.</summary>
    public decimal? AgreedPrice { get; set; }

    public PrepaymentStatus PrepaymentStatus { get; set; } = PrepaymentStatus.None;
    public decimal? PrepaymentAmount { get; set; }

    /// <summary>Money actually received in total (never assumed from the agreed price).</summary>
    public decimal? PaidAmount { get; set; }

    // ── Hours ─────────────────────────────────────────────────
    /// <summary>Planned hours for small orders without estimate lines.</summary>
    public decimal? PlannedHours { get; set; }

    /// <summary>Set when the client approves the estimate; the estimate is locked after that.</summary>
    public DateTime? EstimateApprovedAt { get; set; }

    public int ProgressPercent { get; set; }

    // ── Dates (kept separate on purpose) ──────────────────────
    /// <summary>Last day to send the proposal.</summary>
    public DateTime? ResponseDeadline { get; set; }
    public DateTime? BidSentAt { get; set; }
    /// <summary>When to contact the client next (follow-up).</summary>
    public DateTime? NextContactAt { get; set; }
    public DateTime? StartDate { get; set; }
    /// <summary>Delivery deadline.</summary>
    public DateTime? DueDate { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public DateTime? ExpectedPaymentAt { get; set; }
    public DateTime? PaidAt { get; set; }
    /// <summary>Set for Paid and Lost.</summary>
    public DateTime? CompletedAt { get; set; }

    /// <summary>Lessons learned after the project: what went well, what to improve.</summary>
    public string? Retrospective { get; set; }

    public Guid? LeadId { get; set; }
    public Lead? Lead { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<EstimateItem> EstimateItems { get; set; } = [];
    public ICollection<ProjectLogEntry> LogEntries { get; set; } = [];
    public ICollection<ProjectQuestion> Questions { get; set; } = [];
    public ICollection<ProjectResource> Resources { get; set; } = [];
    public ICollection<Reminder> Reminders { get; set; } = [];
    public ICollection<TaskItem> Tasks { get; set; } = [];

    public bool IsEstimateLocked => EstimateApprovedAt.HasValue;
    public bool IsClosed => Status is ProjectStatus.Paid or ProjectStatus.Lost;
    /// <summary>Work is finished (delivered or paid) — hours are final.</summary>
    public bool IsWorkDone => Status is ProjectStatus.Delivered or ProjectStatus.Paid;
}

/// <summary>One line of the estimate (calculation sheet) prepared before work starts.</summary>
public class EstimateItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;

    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal Hours { get; set; }

    /// <summary>Overrides the project hourly rate for this line when set.</summary>
    public decimal? Rate { get; set; }

    public int SortOrder { get; set; }
}

public enum LogEntryType
{
    WorkReport,     // what was done (with hours)
    Meeting,        // call / meeting with the client
    ClientMessage,  // important message from the client
    ChangeRequest,  // client asked for a change in scope
    Note,
    StatusChange,   // written automatically
    Question,       // question asked / answered (written automatically)
    Payment         // payment recorded (written automatically)
}

/// <summary>Project journal: work reports, meetings, client communication, scope changes, history.</summary>
public class ProjectLogEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;

    public LogEntryType Type { get; set; } = LogEntryType.WorkReport;
    public DateTime Date { get; set; } = DateTime.UtcNow;
    public string Summary { get; set; } = string.Empty;
    public string? Details { get; set; }
    public decimal Hours { get; set; }

    /// <summary>Money received, for Payment entries (in the project's currency).</summary>
    public decimal? Amount { get; set; }

    /// <summary>Progress snapshot recorded with this entry (updates the project when set).</summary>
    public int? ProgressPercent { get; set; }

    public string? CreatedById { get; set; }
    public ApplicationUser? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public enum QuestionStatus
{
    Open,
    Answered,
    Dropped   // no longer relevant
}

/// <summary>A question to the client that must be answered before (or during) the work.</summary>
public class ProjectQuestion
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;

    public string Text { get; set; } = string.Empty;
    public QuestionStatus Status { get; set; } = QuestionStatus.Open;
    public string? Answer { get; set; }

    public DateTime AskedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ResolvedAt { get; set; }
}

public enum ResourceKind
{
    Repository,
    Documentation,
    Staging,
    Production,
    Delivery,     // delivered artifacts
    Credentials,  // WHERE a secret is stored — never the secret itself
    Other
}

/// <summary>Project links and environments. Secrets are never stored: only where to find them.</summary>
public class ProjectResource
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;

    public ResourceKind Kind { get; set; } = ResourceKind.Other;
    public string Title { get; set; } = string.Empty;
    public string? Url { get; set; }
    /// <summary>Purpose / hosting note, or for credentials: where the secret lives (vault, folder…).</summary>
    public string? Note { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public enum ReminderKind
{
    ResponseDeadline,  // send the proposal before the listing closes
    FollowUp,          // no answer from the client / planned next contact
    DeliveryDeadline,  // delivery date is close
    PaymentDue         // work delivered, payment expected
}

public enum ReminderStatus
{
    Scheduled,  // will show up at RemindAt (shown in-app only — no external channel)
    Read        // the user acknowledged it
}

/// <summary>
/// In-app reminder derived from project dates. At most one per (project, kind):
/// moving a date updates the same reminder instead of creating a duplicate.
/// </summary>
public class Reminder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;

    public ReminderKind Kind { get; set; }
    /// <summary>The date the reminder is about (deadline, follow-up, expected payment).</summary>
    public DateTime DueAt { get; set; }
    /// <summary>When it starts showing (DueAt minus lead time).</summary>
    public DateTime RemindAt { get; set; }

    public ReminderStatus Status { get; set; } = ReminderStatus.Scheduled;
    public DateTime? ReadAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
