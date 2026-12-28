using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Controllers;

/// <param name="New">Messages of assistants the user has not seen.</param>
public record DiscussionDto(
    Guid Id, string Title, string? Place, DiscussionPriority Priority, DiscussionStatus Status, bool Confirmed,
    string? Summary, string? SummaryBy, DateTime? SummaryAt, int Messages, int New, DateTime CreatedAt, DateTime LastMessageAt);

/// <summary>A topic with messages of assistants the user has not seen; the author and the text's beginning are of the first of them.</summary>
public record NewRepliesDto(Guid Id, string Title, int Count, Guid MessageId, string Author, string Text, DateTime At);
public record DiscussionMessageDto(Guid Id, string Author, bool ByUser, string Text, DiscussionStatus? Conclusion, DateTime CreatedAt);
public record DiscussionThreadDto(DiscussionDto Discussion, List<DiscussionMessageDto> Messages);

/// <summary>A model the user can ask for its opinion with a button.</summary>
public record AdviserDto(string Provider, string Name);
/// <param name="Left">How many answers are left for these 24 hours.</param>
public record AdvisersDto(List<AdviserDto> Advisers, int Left);
public record AskOpinionRequest(List<string>? Providers);
public record NoOpinionDto(string Name, string Reason);
/// <param name="Failed">The models that did not answer; the answers of the others are in the conversation.</param>
public record OpinionsDto(DiscussionThreadDto Thread, List<NoOpinionDto> Failed);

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
public class DiscussionsController(AppDbContext db, DiscussionAdvisers advisers) : ControllerBase
{
    private string CurrentUserId =>
        User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)!;

    private IQueryable<Discussion> Mine => db.Discussions.Where(d => d.UserId == CurrentUserId);

    [HttpGet]
    public async Task<List<DiscussionDto>> List(CancellationToken ct) =>
        await ToDto(Mine.OrderByDescending(d => d.LastMessageAt).Take(300)).ToListAsync(ct);

    /// <summary>For the bell: topics with something new, the latest first. Marks nothing as read.</summary>
    [HttpGet("unread")]
    public async Task<List<NewRepliesDto>> Unread(CancellationToken ct) =>
        await Mine.AsNoTracking()
            .Select(d => new { d.Id, d.Title, d.LastMessageAt, New = d.Messages.Where(m => !m.ByUser && (d.UserReadAt == null || m.CreatedAt > d.UserReadAt)) })
            .Where(d => d.New.Any())
            .OrderByDescending(d => d.LastMessageAt).Take(20)
            .Select(d => new { d.Id, d.Title, d.LastMessageAt, Count = d.New.Count(), First = d.New.OrderBy(m => m.CreatedAt).First() })
            .Select(d => new NewRepliesDto(d.Id, d.Title, d.Count, d.First.Id, d.First.AuthorName,
                d.First.Text.Length > 200 ? d.First.Text.Substring(0, 200) + "…" : d.First.Text, d.LastMessageAt))
            .ToListAsync(ct);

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

    /// <summary>The models that can be asked (those with a key on the server).</summary>
    [HttpGet("advisers")]
    public async Task<AdvisersDto> Advisers(CancellationToken ct) =>
        new(advisers.Available.Select(a => new AdviserDto(a.Provider, a.Name)).ToList(), await advisers.LeftTodayAsync(CurrentUserId, ct));

    /// <summary>
    /// The chosen models read the topic and answer in it, once each. The topic's text goes to their providers.
    /// The answers are new for the user (the bell shows them) until he reads the topic.
    /// </summary>
    [HttpPost("{id:guid}/opinions")]
    public async Task<ActionResult<OpinionsDto>> AskOpinions(Guid id, [FromBody] AskOpinionRequest r, CancellationToken ct)
    {
        var asked = (r.Providers ?? []).Distinct().ToList();
        var chosen = advisers.Available.Where(a => asked.Contains(a.Provider)).ToList();
        if (chosen.Count == 0 || chosen.Count < asked.Count) return Wrong("Choose a model that is set up.");
        var userId = CurrentUserId;
        if (!DiscussionAdvisers.Begin(userId)) return Conflict(new { message = "A model is still answering: wait for it." });
        try
        {
            var d = await Mine.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
            if (d is null) return NotFound();
            if (await advisers.LeftTodayAsync(userId, ct) < chosen.Count)
                return Wrong($"Models give up to {DiscussionAdvisers.DailyLimit} answers in 24 hours: ask later.");
            var messages = await db.DiscussionMessages.AsNoTracking().Where(m => m.DiscussionId == id).OrderBy(m => m.CreatedAt).ToListAsync(ct);

            // From here the page may be closed: the answers are saved all the same
            var opinions = await advisers.AskAsync(d, messages, chosen, CancellationToken.None);
            var topic = await Mine.FirstOrDefaultAsync(x => x.Id == id, CancellationToken.None);
            if (topic is null) return NotFound();
            foreach (var o in opinions.Where(o => o.Text is not null)) db.DiscussionMessages.Add(topic.Say(o.Name, o.Text!));
            await db.SaveChangesAsync(CancellationToken.None);
            return new OpinionsDto((await Thread(id, CancellationToken.None))!,
                opinions.Where(o => o.Failure is not null).Select(o => new NoOpinionDto(o.Name, o.Failure!)).ToList());
        }
        finally
        {
            DiscussionAdvisers.Finish(userId);
        }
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
