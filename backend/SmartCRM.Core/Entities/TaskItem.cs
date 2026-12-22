namespace SmartCRM.Core.Entities;

public enum TaskStatus
{
    Pending,
    InProgress,
    Done
}

public enum TaskPriority
{
    Low,
    Medium,
    High
}

public class TaskItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public TaskStatus Status { get; set; } = TaskStatus.Pending;
    public TaskPriority Priority { get; set; } = TaskPriority.Medium;
    public DateTime? DueDate { get; set; }

    public string? AssignedToId { get; set; }
    public ApplicationUser? AssignedTo { get; set; }

    public Guid? RelatedLeadId { get; set; }
    public Lead? RelatedLead { get; set; }

    public Guid? RelatedDealId { get; set; }
    public Deal? RelatedDeal { get; set; }

    public Guid? RelatedProjectId { get; set; }
    public Project? RelatedProject { get; set; }

    /// <summary>The business in the outreach funnel this task is about (a meeting's next step, a follow-up).</summary>
    public Guid? RelatedProspectId { get; set; }
    public Prospect? RelatedProspect { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
