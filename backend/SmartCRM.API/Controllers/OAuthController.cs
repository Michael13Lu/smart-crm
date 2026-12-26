using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Controllers;

/// <summary>What the assistant asked for, passed on by the site's /connect page.</summary>
public record ConnectRequest(string? ClientId, string? RedirectUri, string? ResponseType, string? CodeChallenge, string? CodeChallengeMethod,
    string? Resource = null, string? State = null, AccessRights? Rights = null);
/// <param name="App">Which assistant asks, by its return address.</param>
/// <param name="DenyUrl">Where to go when the user refuses.</param>
public record ConnectInfo(string App, string ReturnHost, string DenyUrl);
public record ConnectAnswer(string RedirectTo);

/// <summary>
/// Lets ChatGPT (and any assistant that signs in with OAuth instead of a key) connect to /mcp:
/// it registers, sends the user to the site's /connect page, and changes the one-time code it gets back for a token.
/// The token is an ordinary key of the user's (listed, limited and revoked in Settings) that ends after 90 days.
/// </summary>
[ApiController]
public class OAuthController(AppDbContext db, AssistantOAuth oauth) : ControllerBase
{
    private string CurrentUserId =>
        User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)!;

    // ── What an assistant reads first ─────────────────────────────

    [HttpGet("/.well-known/oauth-protected-resource")]
    [HttpGet("/.well-known/oauth-protected-resource/mcp")]
    public IActionResult ProtectedResource() => Ok(new Dictionary<string, object>
    {
        ["resource"] = AssistantOAuth.Resource(Request),
        ["resource_name"] = "Smart CRM",
        ["authorization_servers"] = new[] { AssistantOAuth.Issuer(Request) },
        ["scopes_supported"] = new[] { AssistantOAuth.Scope },
        ["bearer_methods_supported"] = new[] { "header" },
    });

    [HttpGet("/.well-known/oauth-authorization-server")]
    public IActionResult AuthorizationServer()
    {
        var issuer = AssistantOAuth.Issuer(Request);
        return Ok(new Dictionary<string, object>
        {
            ["issuer"] = issuer,
            ["authorization_endpoint"] = $"{AssistantOAuth.FrontendUrl}/connect",
            ["token_endpoint"] = $"{issuer}/oauth/token",
            ["registration_endpoint"] = $"{issuer}/oauth/register",
            ["response_types_supported"] = new[] { "code" },
            ["grant_types_supported"] = new[] { "authorization_code" },
            ["code_challenge_methods_supported"] = new[] { "S256" },
            ["token_endpoint_auth_methods_supported"] = new[] { "none" },
            ["scopes_supported"] = new[] { AssistantOAuth.Scope },
            ["authorization_response_iss_parameter_supported"] = true,
        });
    }

    // ── Registration (RFC 7591) ───────────────────────────────────

    [HttpPost("/oauth/register")]
    [RequestSizeLimit(16 * 1024)]
    public IActionResult Register([FromBody] JsonElement body)
    {
        var uris = body.ValueKind == JsonValueKind.Object && body.TryGetProperty("redirect_uris", out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String ? x.GetString() : null).ToList()
            : [];
        if (oauth.Register(uris) is not { } clientId)
            return OAuthError("invalid_redirect_uri", "Only ChatGPT and Claude can connect this way. Other assistants use a key from Settings.");
        return StatusCode(StatusCodes.Status201Created, new Dictionary<string, object>
        {
            ["client_id"] = clientId,
            ["client_id_issued_at"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            ["client_name"] = AssistantOAuth.AppOf(uris[0])!,
            ["redirect_uris"] = uris,
            ["grant_types"] = new[] { "authorization_code" },
            ["response_types"] = new[] { "code" },
            ["token_endpoint_auth_method"] = "none",
            ["scope"] = AssistantOAuth.Scope,
        });
    }

    // ── The user's decision, from the site's /connect page ────────

    /// <summary>Who is asking, before the user decides.</summary>
    [HttpPost("/api/oauth/check")]
    [Authorize]
    public ActionResult<ConnectInfo> Check(ConnectRequest r) =>
        Problem(r) is { } problem
            ? BadRequest(new { message = problem })
            : new ConnectInfo(AssistantOAuth.AppOf(r.RedirectUri)!, new Uri(r.RedirectUri!).Host, Back(r, "error", "access_denied"));

    /// <summary>The user allowed it: a one-time code, good for five minutes.</summary>
    [HttpPost("/api/oauth/approve")]
    [Authorize]
    public async Task<ActionResult<ConnectAnswer>> Approve(ConnectRequest r, CancellationToken ct)
    {
        if (Problem(r) is { } problem) return BadRequest(new { message = problem });
        var userId = CurrentUserId;
        // Connecting the same app again replaces its key; a new one needs room
        if (!await db.AccessTokens.AnyAsync(t => t.UserId == userId && t.ClientId == r.ClientId, ct)
            && await db.AccessTokens.CountAsync(t => t.UserId == userId, ct) >= AccessTokensController.MaxPerUser)
            return BadRequest(new { message = $"You have {AccessTokensController.MaxPerUser} keys: revoke one you no longer use in Settings first." });

        await db.AssistantCodes.Where(c => c.ExpiresAt < DateTime.UtcNow).ExecuteDeleteAsync(ct);
        var code = AssistantOAuth.NewSecret("");
        var rights = r.Rights ?? new AccessRights();
        db.AssistantCodes.Add(new AssistantCode
        {
            Hash = AccessTokensController.HashOf(code),
            UserId = userId,
            ClientId = r.ClientId!,
            RedirectUri = r.RedirectUri!,
            CodeChallenge = r.CodeChallenge!,
            CanWriteNotes = rights.Notes,
            CanWriteBusinesses = rights.Businesses,
            CanWriteTasks = rights.Tasks,
            CanWriteOrders = rights.Orders,
            CanLeaveRequests = rights.Requests,
            CanWriteJobs = rights.Jobs,
            ExpiresAt = DateTime.UtcNow + AssistantOAuth.CodeLife,
        });
        await db.SaveChangesAsync(ct);
        return new ConnectAnswer(Back(r, "code", code));
    }

    /// <summary>What is wrong with the request, or null. A wrong one is shown on our page and never sent on.</summary>
    private string? Problem(ConnectRequest r)
    {
        if (!oauth.Knows(r.ClientId, r.RedirectUri)) return "Smart CRM does not know the app that asks for access. Start connecting again from the assistant.";
        if (r.ResponseType != "code") return "The assistant asked for a kind of access Smart CRM does not give.";
        if (r.CodeChallengeMethod != "S256" || !AssistantOAuth.IsChallenge(r.CodeChallenge)) return "The assistant's request is not protected (PKCE S256 is required).";
        if (!IsOurResource(r.Resource)) return "The assistant asked for access to another server.";
        if (r.State?.Length > 4000) return "The assistant's request is too long.";
        return null;
    }

    private bool IsOurResource(string? resource) =>
        string.IsNullOrEmpty(resource) || resource.TrimEnd('/') == AssistantOAuth.Resource(Request);

    private string Back(ConnectRequest r, string key, string value)
    {
        var query = new Dictionary<string, string?> { [key] = value, ["iss"] = AssistantOAuth.Issuer(Request) };
        if (!string.IsNullOrEmpty(r.State)) query["state"] = r.State;
        return QueryHelpers.AddQueryString(r.RedirectUri!, query);
    }

    // ── The code for a token ──────────────────────────────────────

    [HttpPost("/oauth/token")]
    [RequestSizeLimit(16 * 1024)]
    public async Task<IActionResult> Token(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        if (!Request.HasFormContentType) return OAuthError("invalid_request", "Send the parameters as a form.");
        var form = await Request.ReadFormAsync(ct);
        if (form["grant_type"] != "authorization_code") return OAuthError("unsupported_grant_type", "Only authorization_code is supported.");
        if (!IsOurResource(form["resource"])) return OAuthError("invalid_target", "This server gives tokens only for its own /mcp.");

        var hash = AccessTokensController.HashOf(form["code"].ToString());
        var code = await db.AssistantCodes.AsNoTracking().FirstOrDefaultAsync(c => c.Hash == hash, ct);
        // Used up by the first try, right or wrong; of two at once only one deletes it
        if (code is null || await db.AssistantCodes.Where(c => c.Id == code.Id).ExecuteDeleteAsync(ct) == 0
            || code.ExpiresAt < DateTime.UtcNow
            || form["client_id"] != code.ClientId || form["redirect_uri"] != code.RedirectUri
            || !AssistantOAuth.Proves(form["code_verifier"], code.CodeChallenge))
            return OAuthError("invalid_grant", "The code is wrong, used or too old. Connect again.");

        var secret = AssistantOAuth.NewSecret(AccessTokensController.Prefix);
        var token = await db.AccessTokens.FirstOrDefaultAsync(t => t.UserId == code.UserId && t.ClientId == code.ClientId, ct);
        if (token is null)
        {
            token = new AccessToken { UserId = code.UserId, ClientId = code.ClientId, Name = AssistantOAuth.AppOf(code.RedirectUri)! };
            db.AccessTokens.Add(token);
        }
        token.Hash = AccessTokensController.HashOf(secret);
        token.Hint = secret[^4..];
        token.ExpiresAt = DateTime.UtcNow + AssistantOAuth.TokenLife;
        token.CanWriteNotes = code.CanWriteNotes;
        token.CanWriteBusinesses = code.CanWriteBusinesses;
        token.CanWriteTasks = code.CanWriteTasks;
        token.CanWriteOrders = code.CanWriteOrders;
        token.CanLeaveRequests = code.CanLeaveRequests;
        token.CanWriteJobs = code.CanWriteJobs;
        await db.SaveChangesAsync(ct);
        return Ok(new Dictionary<string, object>
        {
            ["access_token"] = secret,
            ["token_type"] = "Bearer",
            ["expires_in"] = (int)AssistantOAuth.TokenLife.TotalSeconds,
            ["scope"] = AssistantOAuth.Scope,
        });
    }

    private BadRequestObjectResult OAuthError(string error, string description) =>
        BadRequest(new Dictionary<string, string> { ["error"] = error, ["error_description"] = description });
}
