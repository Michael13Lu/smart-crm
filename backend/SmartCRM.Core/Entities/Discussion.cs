namespace SmartCRM.Core.Entities;

/// <summary>Open = being talked over; Decided = agreed, still to do; Done and Declined are closed.</summary>
public enum DiscussionStatus { Open, Decided, Done, Declined }

public enum DiscussionPriority { Low, Normal, High }

/// <summary>
/// A topic the user, the assistants connected over MCP (ChatGPT, Claude in a chat, Muse) and the developer (Claude Code) talk over.
/// The assistants never hear each other's chats with the user, so they meet here: messages in order, and on top the conclusion
/// that a newcomer reads first. What an assistant writes is advice; the user decides. Private to its owner.
/// </summary>
public class Discussion
{
    public const int MaxTitle = 150, MaxPlace = 150, MaxSummary = 2000;

    public Guid Id { get; set; } = Guid.NewGuid();
    public string UserId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    /// <summary>Which page or part it is about: "demo page, posts".</summary>
    public string? Place { get; set; }
    public DiscussionPriority Priority { get; set; } = DiscussionPriority.Normal;
    public DiscussionStatus Status { get; set; } = DiscussionStatus.Open;

    /// <summary>What it came to, or where it stopped. Earlier ones stay among the messages.</summary>
    public string? Summary { get; set; }
    public string? SummaryBy { get; set; }
    public DateTime? SummaryAt { get; set; }
    /// <summary>The user himself confirmed the status and the conclusion on the site; false = only an assistant says so.</summary>
    public bool Confirmed { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime LastMessageAt { get; set; } = DateTime.UtcNow;
    /// <summary>Up to where the user has read on the site.</summary>
    public DateTime? UserReadAt { get; set; }
    public List<DiscussionMessage> Messages { get; set; } = [];

    /// <summary>A new message of this discussion, for the caller to add to the database.</summary>
    public DiscussionMessage Say(string author, string text, Guid? tokenId = null, bool byUser = false)
    {
        LastMessageAt = DateTime.UtcNow;
        return new DiscussionMessage { DiscussionId = Id, AuthorName = author, Text = text, TokenId = tokenId, ByUser = byUser, CreatedAt = LastMessageAt };
    }

    /// <summary>Sets the status and the conclusion. Returns the message that keeps them in the history, for the caller to add.</summary>
    /// <param name="summary">Null = the conclusion stays as it was.</param>
    public DiscussionMessage Conclude(DiscussionStatus status, string? summary, string author, Guid? tokenId = null, bool byUser = false)
    {
        var message = Say(author, summary ?? $"Status: {status.ToString().ToLowerInvariant()}.", tokenId, byUser);
        message.Conclusion = Status = status;
        Confirmed = byUser;
        if (summary is not null) (Summary, SummaryBy, SummaryAt) = (summary, author, LastMessageAt);
        return message;
    }
}

/// <summary>One message. A conclusion is kept as a message too, so that a new one does not erase the old.</summary>
public class DiscussionMessage
{
    public const int MaxText = 5000;

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DiscussionId { get; set; }
    public Discussion? Discussion { get; set; }
    /// <summary>The key that wrote it; null for the user, and once the key is revoked.</summary>
    public Guid? TokenId { get; set; }
    public AccessToken? Token { get; set; }
    /// <summary>Written by the user on the site, not by an assistant.</summary>
    public bool ByUser { get; set; }
    /// <summary>The key's or the user's name at the time: "ChatGPT".</summary>
    public string AuthorName { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    /// <summary>Set when this message is a conclusion: the status it gave.</summary>
    public DiscussionStatus? Conclusion { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Up to where an assistant's key has read a discussion.</summary>
public class DiscussionRead
{
    public Guid DiscussionId { get; set; }
    public Guid TokenId { get; set; }
    public DateTime ReadAt { get; set; }
}
