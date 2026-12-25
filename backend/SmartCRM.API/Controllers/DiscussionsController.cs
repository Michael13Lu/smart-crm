using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Controllers;

/// <param name="New">Messages of assistants the user has not seen.</param>
public record DiscussionDto(
    Guid Id, string Title, string? Place, DiscussionPriority Priority, DiscussionStatus Status, bool Confirmed,
    string? Summary, string? SummaryBy, DateTime? SummaryAt, int Messages, int New, DateTime CreatedAt, DateTime LastMessageAt);

public record DiscussionMessageDto(Guid Id, string Author, bool ByUser, string Text, DiscussionStatus? Conclusion, DateTime CreatedAt);
public record DiscussionThreadDto(DiscussionDto Discussion, List<DiscussionMessageDto> Messages);

public record StartDiscussionRequest(string? Title, string? Text);
public record DiscussionReplyRequest(string? Text);
/// <param name="Summary">The conclusion; empty = it stays as it was.</param>
public record ConcludeDiscussionRequest(DiscussionStatus Status, string? Summary);

/// <summary>
/// The user's side of the discussions with his assistants and the developer (their side is the MCP tools).
/// Every discussion is private to its owner — admins included. What the user sets here counts as confirmed.
/// </summary>
[ApiController]
[Route("api/discussions")]
[Authorize]
public class DiscussionsController(AppDbContext db) : ControllerBase
{
    private string CurrentUserId =>
        User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)!;

    private IQueryable<Discussion> Mine => db.Discussions.Where(d => d.UserId == CurrentUserId);

    [HttpGet]
    public async Task<List<DiscussionDto>> List(CancellationToken ct) =>
        await ToDto(Mine.OrderByDescending(d => d.LastMessageAt).Take(300)).ToListAsync(ct);

    /// <summary>The whole conversation. The answer still says what was new; after it nothing is.</summary>
    [HttpPost("{id:guid}/read")]
    public async Task<ActionResult<DiscussionThreadDto>> Read(Guid id, CancellationToken ct)
    {
        var thread = await Thread(id, ct);
        if (thread is null) return NotFound();
        var upTo = thread.Discussion.LastMessageAt;
        await Mine.Where(d => d.Id == id && (d.UserReadAt == null || d.UserReadAt < upTo)).ExecuteUpdateAsync(s => s.SetProperty(d => d.UserReadAt, upTo), ct);
        return thread;
    }

    [HttpPost]
    public async Task<ActionResult<DiscussionThreadDto>> Start([FromBody] StartDiscussionRequest r, CancellationToken ct)
    {
        var title = r.Title?.Trim() ?? "";
        if (title.Length is 0 or > Discussion.MaxTitle) return Wrong($"Give a title of up to {Discussion.MaxTitle} characters.");
        if (Check(r.Text, out var text) is { } error) return error;
        var d = new Discussion { UserId = CurrentUserId, Title = title };
        db.Discussions.Add(d);
        return await Add(d, d.Say(await MyName(ct), text, byUser: true), ct);
    }

    [HttpPost("{id:guid}/messages")]
    public async Task<ActionResult<DiscussionThreadDto>> Reply(Guid id, [FromBody] DiscussionReplyRequest r, CancellationToken ct)
    {
        if (Check(r.Text, out var text) is { } error) return error;
        var d = await Mine.FirstOrDefaultAsync(x => x.Id == id, ct);
        return d is null ? NotFound() : await Add(d, d.Say(await MyName(ct), text, byUser: true), ct);
    }

    /// <summary>Sets the status and the conclusion, or confirms what an assistant wrote (the same status, no new text).</summary>
    [HttpPost("{id:guid}/conclude")]
    public async Task<ActionResult<DiscussionThreadDto>> Conclude(Guid id, [FromBody] ConcludeDiscussionRequest r, CancellationToken ct)
    {
        if (!Enum.IsDefined(r.Status)) return Wrong("Choose a status.");
        var summary = string.IsNullOrWhiteSpace(r.Summary) ? null : r.Summary.Trim();
        if (summary?.Length > Discussion.MaxSummary) return Wrong($"The conclusion can be up to {Discussion.MaxSummary} characters.");
        var d = await Mine.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (d is null) return NotFound();
        if (summary == d.Summary) summary = null;
        var name = await MyName(ct);
        if (summary is not null || r.Status != d.Status) return await Add(d, d.Conclude(r.Status, summary, name, byUser: true), ct);
        if (d.Confirmed) return (await Thread(id, ct))!;
        var confirmed = d.Conclude(r.Status, null, name, byUser: true);
        confirmed.Text = "Confirmed.";
        return await Add(d, confirmed, ct);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct) =>
        await Mine.Where(d => d.Id == id).ExecuteDeleteAsync(ct) == 0 ? NotFound() : NoContent();

    private async Task<ActionResult<DiscussionThreadDto>> Add(Discussion d, DiscussionMessage message, CancellationToken ct)
    {
        db.DiscussionMessages.Add(message);
        await db.SaveChangesAsync(ct);
        return (await Thread(d.Id, ct))!;
    }

    private async Task<DiscussionThreadDto?> Thread(Guid id, CancellationToken ct)
    {
        var d = await ToDto(Mine.Where(x => x.Id == id)).FirstOrDefaultAsync(ct);
        if (d is null) return null;
        var messages = await db.DiscussionMessages.Where(m => m.DiscussionId == id).OrderBy(m => m.CreatedAt)
            .Select(m => new DiscussionMessageDto(m.Id, m.AuthorName, m.ByUser, m.Text, m.Conclusion, m.CreatedAt)).ToListAsync(ct);
        return new DiscussionThreadDto(d, messages);
    }

    private static IQueryable<DiscussionDto> ToDto(IQueryable<Discussion> query) => query.AsNoTracking().Select(d => new DiscussionDto(
        d.Id, d.Title, d.Place, d.Priority, d.Status, d.Confirmed, d.Summary, d.SummaryBy, d.SummaryAt, d.Messages.Count,
        d.Messages.Count(m => !m.ByUser && (d.UserReadAt == null || m.CreatedAt > d.UserReadAt)), d.CreatedAt, d.LastMessageAt));

    private async Task<string> MyName(CancellationToken ct)
    {
        var name = await db.Users.Where(u => u.Id == CurrentUserId).Select(u => u.FullName).FirstOrDefaultAsync(ct);
        return string.IsNullOrWhiteSpace(name) ? "User" : name.Length > 100 ? name[..100] : name;
    }

    private ActionResult? Check(string? value, out string text)
    {
        text = value?.Trim() ?? "";
        return text.Length is 0 or > DiscussionMessage.MaxText ? Wrong($"Write a message of up to {DiscussionMessage.MaxText} characters.") : null;
    }

    private BadRequestObjectResult Wrong(string message) => BadRequest(new { message });
}
