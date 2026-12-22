using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Controllers;

public record AccessTokenDto(Guid Id, string Name, string Hint, bool CanWrite, DateTime CreatedAt, DateTime? LastUsedAt);
/// <param name="Token">The key itself: shown only in this answer, never again.</param>
public record CreatedAccessTokenDto(AccessTokenDto Info, string Token);
public record CreateAccessTokenRequest(string? Name, bool CanWrite = false);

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
            .Select(t => new AccessTokenDto(t.Id, t.Name, t.Hint, t.CanWrite, t.CreatedAt, t.LastUsedAt))
            .ToListAsync(ct);

    [HttpPost]
    public async Task<ActionResult<CreatedAccessTokenDto>> Create(CreateAccessTokenRequest request, CancellationToken ct)
    {
        var name = (request.Name ?? "").Trim();
        if (name.Length == 0) return BadRequest(new { message = "Name the key: where will you use it?" });
        if (name.Length > MaxName) return BadRequest(new { message = $"The name can be up to {MaxName} characters." });
        if (await db.AccessTokens.CountAsync(t => t.UserId == CurrentUserId, ct) >= MaxPerUser)
            return BadRequest(new { message = $"You have {MaxPerUser} keys: revoke one you no longer use first." });

        var token = Prefix + Base64Url(RandomNumberGenerator.GetBytes(32));
        var entity = new AccessToken
        {
            UserId = CurrentUserId,
            Name = name,
            Hash = HashOf(token),
            Hint = token[^4..],
            CanWrite = request.CanWrite,
        };
        db.AccessTokens.Add(entity);
        await db.SaveChangesAsync(ct);
        var info = new AccessTokenDto(entity.Id, entity.Name, entity.Hint, entity.CanWrite, entity.CreatedAt, null);
        return CreatedAtAction(nameof(List), null, new CreatedAccessTokenDto(info, token));
    }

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

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
