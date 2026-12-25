namespace SmartCRM.Core.Entities;

/// <summary>
/// An example page for one kind of business (an invented electrician, an invented clinic…): the user shows its link
/// to a real business so that it sees what it could have. Anyone with the link can open it while it is published.
/// </summary>
public class Demo
{
    public const int MaxTitle = 100, MaxSlug = 60;

    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>The group it is shown to. Null = fits any business (or its group was deleted).</summary>
    public Guid? GroupId { get; set; }
    public ProspectGroup? Group { get; set; }
    /// <summary>The user's own name for it; visitors never see it.</summary>
    public string Title { get; set; } = string.Empty;
    /// <summary>The end of its public address: /demo/{slug}.</summary>
    public string Slug { get; set; } = string.Empty;
    /// <summary>Not published = the link answers "not found".</summary>
    public bool IsPublished { get; set; }
    /// <summary>What the page says, as JSON (DemoContent in the API).</summary>
    public string Content { get; set; } = "{}";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
