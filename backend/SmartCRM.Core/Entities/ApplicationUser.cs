using Microsoft.AspNetCore.Identity;

namespace SmartCRM.Core.Entities;

public class ApplicationUser : IdentityUser
{
    public string FullName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public bool IsActive { get; set; } = true;

    // Telegram notifications: the chat the bot writes to, a one-time code to link it,
    // and the local day the morning digest was last sent (so it goes out once a day).
    public long? TelegramChatId { get; set; }
    public string? TelegramLinkCode { get; set; }
    public DateTime? TelegramLinkCodeExpiresAt { get; set; }
    public DateOnly? TelegramDigestSentOn { get; set; }

    /// <summary>Find job: a vacancy the user did not touch is deleted this many days after it came; 0 = never.</summary>
    public int VacancyKeepDays { get; set; } = 30;

    // Navigation
    public ICollection<Lead> AssignedLeads { get; set; } = [];
    public ICollection<Deal> AssignedDeals { get; set; } = [];
    public ICollection<TaskItem> AssignedTasks { get; set; } = [];
    public ICollection<ActivityLog> ActivityLogs { get; set; } = [];
}
