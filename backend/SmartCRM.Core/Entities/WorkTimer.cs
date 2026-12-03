namespace SmartCRM.Core.Entities;

/// <summary>
/// A running work timer. Each user has at most one; stopping it writes a work report with the hours
/// into the project journal, so logged hours and the effective hourly rate come from real time.
/// </summary>
public class WorkTimer
{
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser User { get; set; } = null!;

    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;

    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
}
