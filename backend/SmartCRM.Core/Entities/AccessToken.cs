namespace SmartCRM.Core.Entities;

/// <summary>
/// A personal key that lets an AI assistant (Claude, Meta Muse or any other MCP client) work with its owner's data
/// through the MCP server at /mcp. Only the SHA-256 hash of the key is stored: the key itself is shown once, when it is made.
/// It opens nothing but /mcp, sees only what its owner sees, and stops working when it is revoked or the account is disabled.
/// Every key reads; each kind of writing is allowed separately, and a new key writes nothing until the owner allows it.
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
    /// <summary>May add notes.</summary>
    public bool CanWriteNotes { get; set; }
    /// <summary>May add and update businesses and write down contacts with them.</summary>
    public bool CanWriteBusinesses { get; set; }
    /// <summary>May add tasks and mark them done.</summary>
    public bool CanWriteTasks { get; set; }
    /// <summary>May turn businesses into clients, add and update the owner's orders and write down payments.</summary>
    public bool CanWriteOrders { get; set; }
    /// <summary>May start discussions, reply in them, write conclusions and suggest draft prices. Reading them needs no right.</summary>
    public bool CanLeaveRequests { get; set; }
    /// <summary>May add and update vacancies and search profiles of Find job.</summary>
    public bool CanWriteJobs { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastUsedAt { get; set; }

    /// <summary>The app that got it by signing in through the site (OAuth: ChatGPT); null for a key the user made.</summary>
    public string? ClientId { get; set; }
    /// <summary>When it stops working; null for a key the user made.</summary>
    public DateTime? ExpiresAt { get; set; }
}

/// <summary>
/// A one-time code between the user's "Allow" on the site and the assistant's token (OAuth). Lives five minutes;
/// only its hash is stored, and the first try to use it deletes it.
/// </summary>
public class AssistantCode
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Hash { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser? User { get; set; }
    public string ClientId { get; set; } = string.Empty;
    public string RedirectUri { get; set; } = string.Empty;
    /// <summary>PKCE S256: only who started the connection can finish it.</summary>
    public string CodeChallenge { get; set; } = string.Empty;
    public bool CanWriteNotes { get; set; }
    public bool CanWriteBusinesses { get; set; }
    public bool CanWriteTasks { get; set; }
    public bool CanWriteOrders { get; set; }
    public bool CanLeaveRequests { get; set; }
    public bool CanWriteJobs { get; set; }
    public DateTime ExpiresAt { get; set; }
}

/// <summary>
/// One change an assistant made through the MCP server: which key, which tool, what it touched, when.
/// Lets the owner see what Muse or Claude added, and makes a repeated call with the same idempotency key
/// return the first answer instead of doing the work twice.
/// </summary>
public class AssistantAction
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string UserId { get; set; } = string.Empty;
    /// <summary>The key used; null once the key is revoked (the entry stays).</summary>
    public Guid? TokenId { get; set; }
    public AccessToken? Token { get; set; }
    /// <summary>The key's name at the time, so the entry still says who did it after the key is gone.</summary>
    public string TokenName { get; set; } = string.Empty;
    public string Tool { get; set; } = string.Empty;
    /// <summary>"business", "contact", "note"…</summary>
    public string ObjectType { get; set; } = string.Empty;
    public Guid? ObjectId { get; set; }
    public string ObjectName { get; set; } = string.Empty;
    /// <summary>What was done, in a few words: "added", "updated: status, nextContactAt".</summary>
    public string Summary { get; set; } = string.Empty;
    public string? IdempotencyKey { get; set; }
    /// <summary>The answer given, returned again for a repeated idempotency key.</summary>
    public string? Result { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
