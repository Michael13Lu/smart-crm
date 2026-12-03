namespace SmartCRM.Core.Entities;

/// <summary>Lifecycle of a client order, from the first bid to delivery.</summary>
public enum ProjectStatus
{
    Bid,          // proposal sent, waiting for the client
    Estimating,   // requirements clarified, estimate being prepared
    Approved,     // estimate approved by the client, work not started
    InProgress,
    Review,       // delivered, waiting for client feedback / acceptance
    Completed,
    Cancelled
}

/// <summary>A client order: what the client asked for, the estimate, and the work log.</summary>
public class Project
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = string.Empty;

    /// <summary>Client requirements (the brief / spec as agreed).</summary>
    public string? Requirements { get; set; }

    public ProjectStatus Status { get; set; } = ProjectStatus.Bid;

    /// <summary>Where the order came from: XPlace, Upwork, referral, direct…</summary>
    public string? Platform { get; set; }
    public string? ProjectUrl { get; set; }

    public string Currency { get; set; } = "ILS";
    public decimal HourlyRate { get; set; }

    /// <summary>Client budget as stated in the request (if any).</summary>
    public decimal? ClientBudget { get; set; }

    /// <summary>Final price agreed with the client.</summary>
    public decimal? AgreedPrice { get; set; }

    /// <summary>Set when the client approves the estimate; the estimate is locked after that.</summary>
    public DateTime? EstimateApprovedAt { get; set; }

    public int ProgressPercent { get; set; }

    public DateTime? StartDate { get; set; }
    public DateTime? DueDate { get; set; }
    public DateTime? CompletedAt { get; set; }

    /// <summary>Lessons learned after the project: what went well, what to improve.</summary>
    public string? Retrospective { get; set; }

    public Guid? LeadId { get; set; }
    public Lead? Lead { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<EstimateItem> EstimateItems { get; set; } = [];
    public ICollection<ProjectLogEntry> LogEntries { get; set; } = [];

    public bool IsEstimateLocked => EstimateApprovedAt.HasValue;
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
    Note
}

/// <summary>Project journal: work reports, meetings, client communication, scope changes.</summary>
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

    /// <summary>Progress snapshot recorded with this entry (updates the project when set).</summary>
    public int? ProgressPercent { get; set; }

    public string? CreatedById { get; set; }
    public ApplicationUser? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
