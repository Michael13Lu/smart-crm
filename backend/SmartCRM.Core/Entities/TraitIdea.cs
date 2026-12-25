namespace SmartCRM.Core.Entities;

public enum TraitIdeaStatus
{
    Proposed,   // just put on the board
    Discussing, // someone argued about it
    Accepted,   // a person accepted it: it became a characteristic
    Rejected,   // a person rejected it, with the reason (stays on the board, crossed out)
}

public enum TraitIdeaStance
{
    Note,
    For,
    Against,
}

/// <summary>
/// A candidate characteristic on the brainstorm board of one group (or of all businesses): what to describe the businesses by,
/// why it matters and how to check it. Anyone (a person or a model) may propose and argue; only a person accepts it,
/// and then it becomes a real <see cref="ProspectTrait"/> of that group.
/// </summary>
public class TraitIdea
{
    public const int MaxWhy = 500;
    public const int MaxHowToCheck = 300;
    public const int MaxReason = 500;
    public const int MaxBy = 150;

    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>The board it is on: a group, or null for the board of all businesses.</summary>
    public Guid? GroupId { get; set; }
    public ProspectGroup? Group { get; set; }

    public string Name { get; set; } = string.Empty;
    public TraitKind Kind { get; set; }
    public List<string> Options { get; set; } = [];
    /// <summary>What it tells about the business, what to offer when it has it or not.</summary>
    public string? Why { get; set; }
    /// <summary>Where to look: Google Maps, the website, a call, Instagram…</summary>
    public string? HowToCheck { get; set; }
    /// <summary>The points the characteristic would give, and for which answers (see <see cref="ProspectTrait"/>).</summary>
    public int Weight { get; set; }
    public List<string> PointsFor { get; set; } = [];

    public TraitIdeaStatus Status { get; set; } = TraitIdeaStatus.Proposed;
    /// <summary>Why it was rejected.</summary>
    public string? Reason { get; set; }
    public string ProposedBy { get; set; } = string.Empty;
    /// <summary>A language model proposed it (a person may have put it on the board).</summary>
    public bool ByAssistant { get; set; }
    public string? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    /// <summary>The characteristic made from it when accepted; null again if that characteristic is deleted.</summary>
    public Guid? TraitId { get; set; }
    public ProspectTrait? Trait { get; set; }

    /// <summary>Where the card lies on the board.</summary>
    public int X { get; set; }
    public int Y { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<TraitIdeaComment> Comments { get; set; } = [];
}

/// <summary>An argument under a card: for, against, or a remark.</summary>
public class TraitIdeaComment
{
    public const int MaxText = 1000;

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid IdeaId { get; set; }
    public TraitIdea? Idea { get; set; }
    public TraitIdeaStance Stance { get; set; }
    public string Text { get; set; } = string.Empty;
    public string AuthorName { get; set; } = string.Empty;
    public bool ByAssistant { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
