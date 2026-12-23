using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Controllers;

public record TraitIdeaCommentDto(Guid Id, string Stance, string Text, string AuthorName, bool ByAssistant, DateTime CreatedAt);

/// <param name="TraitDeleted">It was accepted, but its characteristic has been deleted since.</param>
public record TraitIdeaDto(Guid Id, Guid? GroupId, string Name, string Kind, List<string> Options, string? Why, string? HowToCheck,
    string Status, string? Reason, string ProposedBy, bool ByAssistant, string? DecidedBy, DateTime? DecidedAt, Guid? TraitId, bool TraitDeleted,
    int X, int Y, DateTime CreatedAt, DateTime UpdatedAt, List<TraitIdeaCommentDto> Comments);

/// <param name="Characteristics">What these businesses are already described by (for all businesses and for this group).</param>
public record BrainstormDto(Guid? GroupId, string Title, int Businesses, List<ProspectTraitDto> Characteristics, List<TraitIdeaDto> Ideas);

/// <param name="GroupId">Null = the board of all businesses.</param>
public record BrainstormSummaryDto(Guid? GroupId, string Title, int Businesses, int Open, int Accepted, int Rejected);

/// <param name="FromModel">The model that proposed it, when a person puts a model's suggestion on the board.</param>
public record SaveTraitIdeaRequest(string? Name, string? Kind, List<string>? Options, string? Why, string? HowToCheck, Guid? GroupId,
    int? X, int? Y, string? FromModel);

public record MoveTraitIdeaRequest(int X, int Y);
public record RejectTraitIdeaRequest(string? Reason);
public record TraitIdeaCommentRequest(string? Stance, string? Text);

/// <param name="IdeaId">The card the question is about; null = the whole board.</param>
public record BrainstormDiscussRequest(Guid? GroupId, Guid? IdeaId, string? Question, List<ChatTurn>? History);

/// <param name="Problem">Why it cannot go on the board (already there, already a characteristic, not valid); null = it can.</param>
public record TraitIdeaSuggestion(string Name, string Kind, List<string> Options, string? Why, string? HowToCheck, string? Problem);

public record BrainstormDiscussDto(string Answer, string Model, string Provider, string? FallbackFrom, string? FallbackReason,
    List<TraitIdeaSuggestion> Suggestions);

/// <summary>
/// The brainstorm of characteristics for one group of businesses (or for all of them): candidate cards with why they matter
/// and how to check them, arguments for and against, and a conversation with the user's model that may suggest new cards.
/// Anyone with the right to edit businesses proposes and argues; a card becomes a characteristic only when a person accepts it.
/// </summary>
[ApiController]
[Route("api/trait-ideas")]
[Authorize]
public partial class TraitIdeasController(AppDbContext db, JobAnalyzers analyzers, LeadSearchService search, ILogger<TraitIdeasController> log)
    : ControllerBase
{
    public const int MaxIdeas = 200;
    public const int MaxSuggestions = 6;
    public const int MaxContext = 12_000;
    public const int SampleBusinesses = 25;
    private const int MaxPosition = 100_000;

    private string CurrentUserId =>
        User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)
        ?? throw new UnauthorizedAccessException();

    private BadRequestObjectResult Problem400(string message) => BadRequest(new { message });

    private async Task<string> MyNameAsync(CancellationToken ct) =>
        (await db.Users.AsNoTracking().Where(u => u.Id == CurrentUserId).Select(u => u.FullName).FirstOrDefaultAsync(ct))?.Trim() is { Length: > 0 } n
            ? n : "Someone";

    /// <summary>Every board: all businesses first, then each active group, with how many cards are open, accepted and rejected.</summary>
    [HttpGet("boards")]
    public async Task<ActionResult<IEnumerable<BrainstormSummaryDto>>> Boards(CancellationToken ct)
    {
        var groups = await db.ProspectGroups.AsNoTracking().Where(g => g.IsActive).OrderBy(g => g.SortOrder).ThenBy(g => g.Name)
            .Select(g => new { g.Id, g.Name, Count = g.Prospects.Count }).ToListAsync(ct);
        var counts = await db.TraitIdeas.AsNoTracking().GroupBy(i => new { i.GroupId, i.Status })
            .Select(g => new { g.Key.GroupId, g.Key.Status, Count = g.Count() }).ToListAsync(ct);
        int Of(Guid? group, params TraitIdeaStatus[] s) => counts.Where(c => c.GroupId == group && s.Contains(c.Status)).Sum(c => c.Count);
        BrainstormSummaryDto Row(Guid? id, string title, int businesses) => new(id, title, businesses,
            Of(id, TraitIdeaStatus.Proposed, TraitIdeaStatus.Discussing), Of(id, TraitIdeaStatus.Accepted), Of(id, TraitIdeaStatus.Rejected));
        var list = new List<BrainstormSummaryDto> { Row(null, "All businesses", await db.Prospects.CountAsync(ct)) };
        list.AddRange(groups.Select(g => Row(g.Id, g.Name, g.Count)));
        return list;
    }

    /// <summary>One board: its cards with their arguments and the characteristics these businesses already have.</summary>
    [HttpGet("board")]
    public async Task<ActionResult<BrainstormDto>> Board([FromQuery] Guid? groupId, CancellationToken ct)
    {
        var board = await LoadBoardAsync(groupId, ct);
        return board is null ? NotFound() : board;
    }

    private async Task<BrainstormDto?> LoadBoardAsync(Guid? groupId, CancellationToken ct)
    {
        string title;
        int businesses;
        if (groupId is { } g)
        {
            var group = await db.ProspectGroups.AsNoTracking().Where(x => x.Id == g)
                .Select(x => new { x.Name, Count = x.Prospects.Count }).FirstOrDefaultAsync(ct);
            if (group is null) return null;
            (title, businesses) = (group.Name, group.Count);
        }
        else
            (title, businesses) = ("All businesses", await db.Prospects.CountAsync(ct));

        var traits = (await ProspectTraitsController.ListAsync(db, includeOwn: false, ct))
            .Where(t => t.GroupId == null || t.GroupId == groupId).ToList();
        var ideas = await db.TraitIdeas.AsNoTracking().Include(i => i.Comments).Where(i => i.GroupId == groupId)
            .OrderBy(i => i.CreatedAt).ToListAsync(ct);
        return new BrainstormDto(groupId, title, businesses, traits, ideas.Select(ToDto).ToList());
    }

    internal static TraitIdeaDto ToDto(TraitIdea i) => new(
        i.Id, i.GroupId, i.Name, ProspectTraitRules.KindName(i.Kind), i.Options, i.Why, i.HowToCheck, Snake(i.Status), i.Reason,
        i.ProposedBy, i.ByAssistant, i.DecidedBy, i.DecidedAt, i.TraitId, i.Status == TraitIdeaStatus.Accepted && i.TraitId is null,
        i.X, i.Y, i.CreatedAt, i.UpdatedAt,
        i.Comments.OrderBy(c => c.CreatedAt).Select(c => new TraitIdeaCommentDto(c.Id, Snake(c.Stance), c.Text, c.AuthorName, c.ByAssistant, c.CreatedAt)).ToList());

    private static string Snake<T>(T value) where T : Enum => value.ToString().ToLowerInvariant();

    private async Task<TraitIdeaDto> OneAsync(Guid id, CancellationToken ct) =>
        ToDto(await db.TraitIdeas.AsNoTracking().Include(i => i.Comments).FirstAsync(i => i.Id == id, ct));

    /// <summary>The checked text of a card, or the problem with it.</summary>
    internal static string? CheckCard(string? why, string? howToCheck, out string? cleanWhy, out string? cleanHow)
    {
        cleanWhy = string.IsNullOrWhiteSpace(why) ? null : why.Trim();
        cleanHow = string.IsNullOrWhiteSpace(howToCheck) ? null : howToCheck.Trim();
        if (cleanWhy is { Length: > TraitIdea.MaxWhy }) return $"“Why it matters” can be up to {TraitIdea.MaxWhy} characters.";
        if (cleanHow is { Length: > TraitIdea.MaxHowToCheck }) return $"“How to check” can be up to {TraitIdea.MaxHowToCheck} characters.";
        return null;
    }

    /// <summary>Why this name cannot go on the board: a card with it is there, or these businesses already have such a characteristic.</summary>
    internal static async Task<string?> ClashAsync(AppDbContext db, string name, Guid? groupId, Guid? except, CancellationToken ct)
    {
        var lower = name.Trim().ToLower();
        var card = await db.TraitIdeas.AsNoTracking().Where(i => i.GroupId == groupId && i.Id != except && i.Name.ToLower() == lower)
            .Select(i => new { i.Name, i.Status, i.Reason, i.TraitId }).FirstOrDefaultAsync(ct);
        if (card is not null)
            return card.Status switch
            {
                TraitIdeaStatus.Rejected => $"“{card.Name}” is already on the board, rejected: {card.Reason}. Reopen that card to discuss it again.",
                TraitIdeaStatus.Accepted when card.TraitId is not null => $"“{card.Name}” was already accepted on this board.",
                _ => $"“{card.Name}” is already on the board.",
            };
        if (await ProspectTraitRules.SameNameAsync(db, name, groupId, null, null, ct) is { } same)
            return $"There is already a characteristic “{same.Name}” ({ProspectTraitsController.Where(same)}).";
        return null;
    }

    [HttpPost]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<TraitIdeaDto>> Create([FromBody] SaveTraitIdeaRequest r, CancellationToken ct)
    {
        var kind = ProspectTraitRules.ParseKind(r.Kind);
        if (kind is null) return Problem400($"The kind is one of: {string.Join(", ", ProspectTraitRules.KindNames)}.");
        if (ProspectTraitRules.CheckDefinition(r.Name, kind.Value, r.Options, out var options) is { } bad) return Problem400(bad);
        if (CheckCard(r.Why, r.HowToCheck, out var why, out var how) is { } badText) return Problem400(badText);
        var model = string.IsNullOrWhiteSpace(r.FromModel) ? null : r.FromModel.Trim();
        if (model is { Length: > 80 }) return Problem400("The model's name is too long.");

        await using var tx = await ProspectTraitRules.LockAsync(db, ct);
        if (r.GroupId is { } g && !await db.ProspectGroups.AnyAsync(x => x.Id == g, ct)) return Problem400("No such group.");
        if (await db.TraitIdeas.CountAsync(i => i.GroupId == r.GroupId, ct) >= MaxIdeas)
            return Problem400($"This board already has {MaxIdeas} cards: delete the ones you no longer need.");
        if (await ClashAsync(db, r.Name!, r.GroupId, null, ct) is { } clash) return Problem400(clash);

        var me = await MyNameAsync(ct);
        var idea = new TraitIdea
        {
            GroupId = r.GroupId, Name = r.Name!.Trim(), Kind = kind.Value, Options = options, Why = why, HowToCheck = how,
            ProposedBy = model is null ? me : $"{model} (AI), put on the board by {me}", ByAssistant = model is not null,
            X = Math.Clamp(r.X ?? 0, -MaxPosition, MaxPosition), Y = Math.Clamp(r.Y ?? 0, -MaxPosition, MaxPosition),
        };
        idea.ProposedBy = idea.ProposedBy[..Math.Min(idea.ProposedBy.Length, TraitIdea.MaxBy)];
        db.TraitIdeas.Add(idea);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Ok(await OneAsync(idea.Id, ct));
    }

    /// <summary>Changes what the card says. An accepted card is a characteristic now: change that instead.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<TraitIdeaDto>> Update(Guid id, [FromBody] SaveTraitIdeaRequest r, CancellationToken ct)
    {
        var kind = ProspectTraitRules.ParseKind(r.Kind);
        if (kind is null) return Problem400($"The kind is one of: {string.Join(", ", ProspectTraitRules.KindNames)}.");
        if (ProspectTraitRules.CheckDefinition(r.Name, kind.Value, r.Options, out var options) is { } bad) return Problem400(bad);
        if (CheckCard(r.Why, r.HowToCheck, out var why, out var how) is { } badText) return Problem400(badText);

        await using var tx = await ProspectTraitRules.LockAsync(db, ct);
        var idea = await db.TraitIdeas.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (idea is null) return NotFound();
        if (idea.Status == TraitIdeaStatus.Accepted && idea.TraitId is not null)
            return Problem400("This card is accepted: change the characteristic itself (Characteristics).");
        if (await ClashAsync(db, r.Name!, idea.GroupId, idea.Id, ct) is { } clash) return Problem400(clash);
        idea.Name = r.Name!.Trim();
        idea.Kind = kind.Value;
        idea.Options = options;
        idea.Why = why;
        idea.HowToCheck = how;
        idea.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Ok(await OneAsync(id, ct));
    }

    [HttpPut("{id:guid}/position")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> Move(Guid id, [FromBody] MoveTraitIdeaRequest r, CancellationToken ct)
    {
        var changed = await db.TraitIdeas.Where(i => i.Id == id).ExecuteUpdateAsync(s => s
            .SetProperty(i => i.X, Math.Clamp(r.X, -MaxPosition, MaxPosition))
            .SetProperty(i => i.Y, Math.Clamp(r.Y, -MaxPosition, MaxPosition)), ct);
        return changed == 0 ? NotFound() : NoContent();
    }

    /// <summary>A person accepts the card: it becomes a characteristic of the board's businesses.</summary>
    [HttpPost("{id:guid}/accept")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<TraitIdeaDto>> Accept(Guid id, CancellationToken ct)
    {
        var idea = await db.TraitIdeas.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, ct);
        if (idea is null) return NotFound();
        if (idea.Status == TraitIdeaStatus.Accepted && idea.TraitId is not null) return Problem400("This card is already accepted.");
        if (idea.Status == TraitIdeaStatus.Rejected) return Problem400("This card is rejected: reopen it first.");

        var (trait, error) = await ProspectTraitsController.CreateAsync(db, idea.Name, ProspectTraitRules.KindName(idea.Kind), idea.Options,
            idea.GroupId, null, null, ct);
        if (error is not null) return Problem400(error);
        var me = await MyNameAsync(ct);
        await db.TraitIdeas.Where(i => i.Id == id).ExecuteUpdateAsync(s => s
            .SetProperty(i => i.Status, TraitIdeaStatus.Accepted).SetProperty(i => i.TraitId, trait!.Id)
            .SetProperty(i => i.DecidedBy, me).SetProperty(i => i.DecidedAt, DateTime.UtcNow)
            .SetProperty(i => i.Reason, (string?)null).SetProperty(i => i.UpdatedAt, DateTime.UtcNow), ct);
        return Ok(await OneAsync(id, ct));
    }

    /// <summary>A person rejects the card, saying why: it stays on the board crossed out, so nobody proposes it again.</summary>
    [HttpPost("{id:guid}/reject")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<TraitIdeaDto>> Reject(Guid id, [FromBody] RejectTraitIdeaRequest r, CancellationToken ct)
    {
        var reason = (r.Reason ?? "").Trim();
        if (reason.Length == 0) return Problem400("Say why it is rejected: the reason stays on the card.");
        if (reason.Length > TraitIdea.MaxReason) return Problem400($"The reason can be up to {TraitIdea.MaxReason} characters.");
        var idea = await db.TraitIdeas.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (idea is null) return NotFound();
        if (idea.Status == TraitIdeaStatus.Accepted && idea.TraitId is not null)
            return Problem400("This card is accepted: delete the characteristic itself if it is not needed.");
        idea.Status = TraitIdeaStatus.Rejected;
        idea.Reason = reason;
        idea.DecidedBy = await MyNameAsync(ct);
        idea.DecidedAt = DateTime.UtcNow;
        idea.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return Ok(await OneAsync(id, ct));
    }

    /// <summary>Brings a rejected card (or an accepted one whose characteristic was deleted) back to the discussion.</summary>
    [HttpPost("{id:guid}/reopen")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<TraitIdeaDto>> Reopen(Guid id, CancellationToken ct)
    {
        var idea = await db.TraitIdeas.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (idea is null) return NotFound();
        var was = idea.Status switch
        {
            TraitIdeaStatus.Rejected => $"It had been rejected: {idea.Reason}",
            TraitIdeaStatus.Accepted when idea.TraitId is null => "It had been accepted, then its characteristic was deleted.",
            _ => null,
        };
        if (was is null) return Problem400(idea.Status == TraitIdeaStatus.Accepted ? "This card is accepted." : "This card is open already.");
        var note = "Back to the discussion. " + was;
        db.TraitIdeaComments.Add(new TraitIdeaComment
        {
            IdeaId = id, Stance = TraitIdeaStance.Note, AuthorName = await MyNameAsync(ct),
            Text = note[..Math.Min(note.Length, TraitIdeaComment.MaxText)],
        });
        idea.Status = TraitIdeaStatus.Discussing;
        idea.Reason = null;
        idea.DecidedBy = null;
        idea.DecidedAt = null;
        idea.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return Ok(await OneAsync(id, ct));
    }

    /// <summary>Takes the card off the board. An accepted card's characteristic stays.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct) =>
        await db.TraitIdeas.Where(i => i.Id == id).ExecuteDeleteAsync(ct) == 0 ? NotFound() : NoContent();

    /// <summary>An argument for or against, or a remark. The first one moves a new card to "discussing".</summary>
    [HttpPost("{id:guid}/comments")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<TraitIdeaDto>> Comment(Guid id, [FromBody] TraitIdeaCommentRequest r, CancellationToken ct)
    {
        if (!Enum.TryParse<TraitIdeaStance>(r.Stance ?? "note", ignoreCase: true, out var stance) || !Enum.IsDefined(stance))
            return Problem400("The stance is one of: for, against, note.");
        var text = (r.Text ?? "").Trim();
        if (text.Length == 0) return Problem400("Write the argument first.");
        if (text.Length > TraitIdeaComment.MaxText) return Problem400($"An argument can be up to {TraitIdeaComment.MaxText} characters.");
        var idea = await db.TraitIdeas.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (idea is null) return NotFound();
        db.TraitIdeaComments.Add(new TraitIdeaComment { IdeaId = id, Stance = stance, Text = text, AuthorName = await MyNameAsync(ct) });
        if (idea.Status == TraitIdeaStatus.Proposed) idea.Status = TraitIdeaStatus.Discussing;
        idea.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return Ok(await OneAsync(id, ct));
    }

    [HttpDelete("{id:guid}/comments/{commentId:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<TraitIdeaDto>> DeleteComment(Guid id, Guid commentId, CancellationToken ct)
    {
        if (await db.TraitIdeaComments.Where(c => c.Id == commentId && c.IdeaId == id).ExecuteDeleteAsync(ct) == 0) return NotFound();
        return Ok(await OneAsync(id, ct));
    }

    /// <summary>
    /// Talks about the board (or one card) with the user's model. The answer may end with suggested cards: they come back
    /// separately, checked, for a person to put on the board. Nothing is stored here.
    /// </summary>
    [HttpPost("discuss")]
    public async Task<ActionResult<BrainstormDiscussDto>> Discuss([FromBody] BrainstormDiscussRequest r, CancellationToken ct)
    {
        var question = (r.Question ?? "").Trim();
        if (question.Length == 0) return Problem400("Write a question first.");
        if (question.Length > BoardsController.MaxQuestion) return Problem400($"The question can be up to {BoardsController.MaxQuestion} characters.");
        var history = r.History ?? [];
        if (history.Count > BoardsController.MaxTurns) return Problem400("The conversation is long: start a new one.");
        if (history.Any(t => t.Text is null || t.Text.Length > BoardsController.MaxTurn || t.Role is not ("user" or "assistant")))
            return Problem400("The conversation could not be read: start a new one.");

        var board = await LoadBoardAsync(r.GroupId, ct);
        if (board is null) return NotFound();
        TraitIdeaDto? focus = null;
        if (r.IdeaId is { } ideaId && (focus = board.Ideas.FirstOrDefault(i => i.Id == ideaId)) is null) return Problem400("That card is not on this board.");

        var group = r.GroupId is { } g ? await db.ProspectGroups.AsNoTracking().FirstAsync(x => x.Id == g, ct) : null;
        var sample = await db.Prospects.AsNoTracking().Where(p => r.GroupId == null || p.GroupId == r.GroupId)
            .OrderByDescending(p => p.UpdatedAt).Take(SampleBusinesses).Select(p => new { p.Name, p.City }).ToListAsync(ct);

        var turns = history.Select(t => new ChatTurn(t.Role, t.Text)).ToList();
        turns.Add(new ChatTurn("user", focus is null ? question : $"About the card “{focus.Name}”:\n{question}"));
        var system = SystemPrompt(board, group, sample.Select(s => string.IsNullOrWhiteSpace(s.City) ? s.Name : $"{s.Name} ({s.City})").ToList());

        var (main, fallback) = await JobAnalysisModels.ForUserAsync(analyzers, await search.GetSettingsAsync(CurrentUserId, ct), ct);
        try
        {
            var (answer, by, from, reason) = await JobAnalysisModels.AskAsync(m => m.Analyzer.ChatAsync(system, turns, m.Model, ct), main, fallback, log, "Brainstorm");
            var (text, raw) = SplitSuggestions(answer);
            var suggestions = new List<TraitIdeaSuggestion>();
            foreach (var s in raw.Take(MaxSuggestions)) suggestions.Add(await CheckSuggestionAsync(s, r.GroupId, ct));
            return new BrainstormDiscussDto(text, by.Model, by.Analyzer.Provider, from, reason, suggestions);
        }
        catch (JobAnalysisException ex)
        {
            return Problem400("The model did not answer: " + ex.Message + ".");
        }
    }

    private async Task<TraitIdeaSuggestion> CheckSuggestionAsync(TraitIdeaSuggestion s, Guid? groupId, CancellationToken ct)
    {
        var kind = ProspectTraitRules.ParseKind(s.Kind);
        string? problem = kind is null ? "unknown kind" : ProspectTraitRules.CheckDefinition(s.Name, kind.Value, s.Options, out _);
        if (problem is null && CheckCard(s.Why, s.HowToCheck, out _, out _) is { } badText) problem = badText;
        if (problem is null) problem = await ClashAsync(db, s.Name, groupId, null, ct);
        var options = kind == TraitKind.Choice ? s.Options : [];
        return s with { Kind = kind is null ? s.Kind : ProspectTraitRules.KindName(kind.Value), Options = options, Problem = problem };
    }

    /// <summary>The answer without its suggestions block, and the cards suggested in it (a JSON list in a ```ideas block).</summary>
    internal static (string Text, List<TraitIdeaSuggestion> Suggestions) SplitSuggestions(string answer)
    {
        var match = IdeasBlock().Match(answer);
        if (!match.Success) return (answer.Trim(), []);
        var text = (answer[..match.Index] + answer[(match.Index + match.Length)..]).Trim();
        var list = new List<TraitIdeaSuggestion>();
        try
        {
            using var doc = JsonDocument.Parse(match.Groups[1].Value);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return (text, []);
            foreach (var e in doc.RootElement.EnumerateArray())
            {
                if (e.ValueKind != JsonValueKind.Object) continue;
                string? Str(string key) => e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()?.Trim() : null;
                var name = Str("name");
                if (string.IsNullOrWhiteSpace(name)) continue;
                var options = e.TryGetProperty("options", out var o) && o.ValueKind == JsonValueKind.Array
                    ? o.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!.Trim()).Where(x => x.Length > 0).ToList()
                    : [];
                list.Add(new TraitIdeaSuggestion(name, Str("kind") ?? "yes_no", options, Str("why"), Str("howToCheck") ?? Str("how_to_check"), null));
            }
        }
        catch (JsonException)
        {
            // A broken block: keep the words, drop the cards
        }
        return (text, list);
    }

    // An unclosed block (the answer was cut off) is taken to the end
    [GeneratedRegex(@"```ideas\s*([\s\S]*?)\s*(?:```|$)", RegexOptions.IgnoreCase)]
    private static partial Regex IdeasBlock();

    /// <summary>The instructions with the whole board as context.</summary>
    internal static string SystemPrompt(BrainstormDto board, ProspectGroup? group, List<string> sample)
    {
        var sb = new StringBuilder();
        sb.Append(group is null ? "The board is about all his businesses (any kind).\n" : $"The board is about the group “{group.Name}”.\n");
        if (group?.NeedsBooking == true) sb.Append("Clients of such businesses usually book appointments.\n");
        var offer = group is null ? null : group.OfferRu ?? group.OfferEn ?? group.OfferHe;
        if (!string.IsNullOrWhiteSpace(offer)) sb.Append($"What he offers them: {offer.Trim()}\n");
        sb.Append($"Businesses on the board: {board.Businesses}.");
        if (sample.Count > 0) sb.Append(" Some of them: ").Append(string.Join("; ", sample)).Append('.');
        sb.Append("\n\nCharacteristics these businesses already have:\n");
        sb.Append(board.Characteristics.Count == 0 ? "- none yet\n"
            : string.Concat(board.Characteristics.Select(t => $"- {t.Name} ({t.Kind}{(t.Options.Count > 0 ? ": " + string.Join(" / ", t.Options) : "")}), {(t.GroupId is null ? "for all businesses" : "for this group")}, checked {t.Checked} of {t.Applies}\n")));
        sb.Append("\nCards on the board:\n");
        if (board.Ideas.Count == 0) sb.Append("- none yet\n");
        foreach (var i in board.Ideas)
        {
            var status = i.Status switch
            {
                "accepted" => i.TraitDeleted ? "ACCEPTED, its characteristic deleted since" : "ACCEPTED",
                "rejected" => $"REJECTED — reason: {i.Reason}",
                _ => i.Status.ToUpperInvariant(),
            };
            sb.Append($"- “{i.Name}” ({i.Kind}{(i.Options.Count > 0 ? ": " + string.Join(" / ", i.Options) : "")}) [{status}], proposed by {i.ProposedBy}\n");
            if (i.Why is not null) sb.Append($"  why: {i.Why}\n");
            if (i.HowToCheck is not null) sb.Append($"  how to check: {i.HowToCheck}\n");
            foreach (var c in i.Comments.TakeLast(6)) sb.Append($"  {c.Stance} — {c.AuthorName}: {c.Text}\n");
        }
        var context = sb.ToString();
        if (context.Length > MaxContext) context = context[..MaxContext] + "\n…(cut)";

        return $$"""
            You help a beginner business consultant in Israel, who also builds IT solutions for small businesses, brainstorm the
            characteristics he will describe and check businesses by. He decides; you are a sparring partner who argues honestly.
            What makes a good characteristic:
            - It changes what he does: what to offer, how to start the conversation, whom to contact first, or whom to skip. Say how.
            - It can be checked from outside (Google Maps, the website, Instagram or Facebook, a phone call, a visit) or in the first call. Say where.
            - It is one clear fact, not an opinion. Prefer yes/no; a choice when there are a few clear answers; a number only when it is easy to get.
            - A few strong ones are better than many weak ones. Say when a card overlaps another one or is too vague.
            Rules:
            - Answer in the language of his question. Short and concrete: lists, no introductions. Simple Markdown: **bold** short headings, "-" lists.
            - Never propose again what is rejected, unless he asks, and respect the reason. Do not propose what the businesses already have.
            - No numbers he did not give you: no percentages, prices or statistics, not even as a guess. Mark guesses as guesses.
            - Do not recommend other companies' products unless he asks to compare.
            - Only he accepts or rejects cards. You may say which ones you would accept or reject and why.
            - When you propose new cards (at most {{MaxSuggestions}} at a time, only when it helps), end the answer with exactly one block:
            ```ideas
            [{"name": "Online booking", "kind": "yes_no", "options": [], "why": "No booking → offer booking through WhatsApp", "howToCheck": "Website and Google Maps profile"}]
            ```
              "kind" is yes_no, number, text or choice; "options" only for choice (2 or more). Names and texts in the language of his question.
              Do not mention the block in the text; he sees the cards as buttons.

            {{context}}
            """;
    }
}
