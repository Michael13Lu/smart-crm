namespace SmartCRM.Core.Entities;

/// <summary>
/// A personal key that lets an AI assistant (Claude, Meta Muse or any other MCP client) work with its owner's data
/// through the MCP server at /mcp. Only the SHA-256 hash of the key is stored: the key itself is shown once, when it is made.
/// It opens nothing but /mcp, sees only what its owner sees, and stops working when it is revoked or the account is disabled.
/// </summary>
public class AccessToken
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser? User { get; set; }

    /// <summary>Where the key is used, in the owner's words: "Claude Code on the laptop", "Muse".</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>SHA-256 of the key, lower-case hex.</summary>
    public string Hash { get; set; } = string.Empty;
    /// <summary>The key's last characters, so the owner can tell keys apart.</summary>
    public string Hint { get; set; } = string.Empty;
    /// <summary>May add notes to the Inbox. Without it the key only reads.</summary>
    public bool CanWrite { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastUsedAt { get; set; }
}
