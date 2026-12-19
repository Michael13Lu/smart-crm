namespace SmartCRM.Core.Entities;

/// <summary>
/// A diagram drawn to think about a business: blocks and arrows (the customer's path, "as is → to be", the money flow,
/// strengths and weaknesses). Filed under a business (Prospects) or a topic like notes. Private to its owner.
/// </summary>
public class Board
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser? User { get; set; }

    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// The drawing as the page keeps it: JSON {"nodes":[{id, position:{x,y}, data:{label, tone}}], "edges":[{id, source, target, label}]}.
    /// The server checks only that it is such an object and not too big.
    /// </summary>
    public string Data { get; set; } = "{\"nodes\":[],\"edges\":[]}";

    public Guid? ProspectId { get; set; }
    public Prospect? Prospect { get; set; }
    public string? Topic { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
