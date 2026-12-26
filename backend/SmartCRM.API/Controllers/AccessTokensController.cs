using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Controllers;

/// <summary>What a key may do besides reading. Every key reads; nothing else unless allowed.</summary>
public record AccessRights(bool Notes = false, bool Businesses = false, bool Tasks = false, bool Orders = false, bool Requests = false, bool Jobs = false);
public record AccessTokenDto(Guid Id, string Name, string Hint, AccessRights Rights, DateTime CreatedAt, DateTime? LastUsedAt, DateTime? ExpiresAt = null);
/// <param name="Token">The key itself: shown only in this answer, never again.</param>
public record CreatedAccessTokenDto(AccessTokenDto Info, string Token);
public record CreateAccessTokenRequest(string? Name, AccessRights? Rights = null);
/// <summary>A change an assistant made, for the list under the keys.</summary>
public record AssistantActionDto(Guid Id, string KeyName, string Tool, string ObjectType, Guid? ObjectId, string ObjectName, string Summary, DateTime CreatedAt);

/// <summary>
/// The user's keys for AI assistants (Claude, Meta Muse…) that connect to the MCP server at /mcp.
/// A key is shown once; only its hash is kept. Each user sees and revokes only their own keys.
/// </summary>
[ApiController]
[Route("api/tokens")]
[Authorize]
public class AccessTokensController(AppDbContext db) : ControllerBase
{
    public const int MaxName = 60;
    public const int MaxPerUser = 10;
    /// <summary>Every key starts with it, so a leaked one is easy to recognise (and to find in a file).</summary>
    public const string Prefix = "scrm_";

    private string CurrentUserId =>
        User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)!;

    [HttpGet]
    public async Task<ActionResult<List<AccessTokenDto>>> List(CancellationToken ct) =>
        await db.AccessTokens.AsNoTracking().Where(t => t.UserId == CurrentUserId).OrderByDescending(t => t.CreatedAt)
            .Select(t => new AccessTokenDto(t.Id, t.Name, t.Hint, new AccessRights(t.CanWriteNotes, t.CanWriteBusinesses, t.CanWriteTasks, t.CanWriteOrders, t.CanLeaveRequests, t.CanWriteJobs),
                t.CreatedAt, t.LastUsedAt, t.ExpiresAt))
            .ToListAsync(ct);

    /// <summary>What the user's assistants changed lately, newest first.</summary>
    [HttpGet("actions")]
    public async Task<ActionResult<List<AssistantActionDto>>> Actions([FromQuery] int limit = 30, CancellationToken ct = default) =>
        await db.AssistantActions.AsNoTracking().Where(a => a.UserId == CurrentUserId).OrderByDescending(a => a.CreatedAt)
            .Take(Math.Clamp(limit, 1, 200))
            .Select(a => new AssistantActionDto(a.Id, a.TokenName, a.Tool, a.ObjectType, a.ObjectId, a.ObjectName, a.Summary, a.CreatedAt))
            .ToListAsync(ct);

    [HttpPost]
    public async Task<ActionResult<CreatedAccessTokenDto>> Create(CreateAccessTokenRequest request, CancellationToken ct)
    {
        var name = (request.Name ?? "").Trim();
        if (name.Length == 0) return BadRequest(new { message = "Name the key: where will you use it?" });
        if (name.Length > MaxName) return BadRequest(new { message = $"The name can be up to {MaxName} characters." });
        if (await db.AccessTokens.CountAsync(t => t.UserId == CurrentUserId, ct) >= MaxPerUser)
            return BadRequest(new { message = $"You have {MaxPerUser} keys: revoke one you no longer use first." });

        var token = SmartCRM.API.Services.AssistantOAuth.NewSecret(Prefix);
        var entity = new AccessToken
        {
            UserId = CurrentUserId,
            Name = name,
            Hash = HashOf(token),
            Hint = token[^4..],
        };
        SetRights(entity, request.Rights ?? new AccessRights());
        db.AccessTokens.Add(entity);
        await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(List), null, new CreatedAccessTokenDto(ToDto(entity), token));
    }

    /// <summary>Changes what the key may do. Takes effect on the assistant's next call.</summary>
    [HttpPut("{id:guid}/rights")]
    public async Task<ActionResult<AccessTokenDto>> SetRights(Guid id, AccessRights rights, CancellationToken ct)
    {
        var token = await db.AccessTokens.FirstOrDefaultAsync(t => t.Id == id && t.UserId == CurrentUserId, ct);
        if (token is null) return NotFound();
        SetRights(token, rights);
        await db.SaveChangesAsync(ct);
        return ToDto(token);
    }

    private static void SetRights(AccessToken t, AccessRights r)
    {
        t.CanWriteNotes = r.Notes;
        t.CanWriteBusinesses = r.Businesses;
        t.CanWriteTasks = r.Tasks;
        t.CanWriteOrders = r.Orders;
        t.CanLeaveRequests = r.Requests;
        t.CanWriteJobs = r.Jobs;
    }

    private static AccessTokenDto ToDto(AccessToken t) =>
        new(t.Id, t.Name, t.Hint, new AccessRights(t.CanWriteNotes, t.CanWriteBusinesses, t.CanWriteTasks, t.CanWriteOrders, t.CanLeaveRequests, t.CanWriteJobs), t.CreatedAt, t.LastUsedAt, t.ExpiresAt);

    /// <summary>Revokes the key at once: the assistant that used it can no longer connect.</summary>
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Revoke(Guid id, CancellationToken ct)
    {
        var token = await db.AccessTokens.FirstOrDefaultAsync(t => t.Id == id && t.UserId == CurrentUserId, ct);
        if (token is null) return NotFound();
        db.AccessTokens.Remove(token);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>SHA-256 of the key in lower-case hex (a random 256-bit key needs no slow hash).</summary>
    public static string HashOf(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
