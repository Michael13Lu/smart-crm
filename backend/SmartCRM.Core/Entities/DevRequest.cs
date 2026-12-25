namespace SmartCRM.Core.Entities;

/// <summary>New = nobody looked yet; Accepted = the user agreed to do it; Declined and Done are closed.</summary>
public enum DevRequestStatus { New, Accepted, Declined, Done }

public enum DevRequestPriority { Low, Normal, High }

/// <summary>
/// Advice for whoever develops Smart CRM (Claude Code), left over MCP by an assistant that cannot change the code itself
/// (ChatGPT, Claude in a chat) after talking it over with the user. The developer reads it, says what is worth doing,
/// and does only what the user agrees to; the answer stays here so the same idea is not brought twice. Private to its owner.
/// </summary>
public class DevRequest
{
    public const int MaxTitle = 150, MaxPlace = 150, MaxWhat = 3000, MaxWhy = 1500, MaxAnswer = 2000;

    public Guid Id { get; set; } = Guid.NewGuid();
    public string UserId { get; set; } = string.Empty;
    /// <summary>The key that left it; null once the key is revoked.</summary>
    public Guid? TokenId { get; set; }
    public AccessToken? Token { get; set; }
    /// <summary>The key's name at the time: "ChatGPT".</summary>
    public string AuthorName { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;
    /// <summary>What to change.</summary>
    public string What { get; set; } = string.Empty;
    /// <summary>What it is good for.</summary>
    public string Why { get; set; } = string.Empty;
    /// <summary>Which page or part: "demo page, posts".</summary>
    public string? Place { get; set; }
    public DevRequestPriority Priority { get; set; } = DevRequestPriority.Normal;

    public DevRequestStatus Status { get; set; } = DevRequestStatus.New;
    /// <summary>The developer's answer: why not, or what was done.</summary>
    public string? Answer { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? AnsweredAt { get; set; }
}
