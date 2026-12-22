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

public record BoardSummaryDto(Guid Id, string Title, Guid? ProspectId, string? ProspectName, string? Topic, int Blocks, DateTime UpdatedAt);
public record BoardDto(Guid Id, string Title, JsonElement Data, Guid? ProspectId, string? ProspectName, string? Topic, DateTime CreatedAt, DateTime UpdatedAt);
/// <param name="Data">The drawing to start with (a template); empty = a blank board.</param>
public record SaveBoardRequest(string? Title, JsonElement? Data, Guid? ProspectId, string? Topic);
/// <param name="Selection">The selected blocks and arrows as text.</param>
/// <param name="History">The conversation so far, oldest first (the page keeps it).</param>
public record DiscussRequest(string? Selection, string? Question, List<ChatTurn>? History);
/// <param name="FallbackFrom">The model that could not answer when the fallback one did.</param>
public record DiscussDto(string Answer, string Model, string Provider, string? FallbackFrom, string? FallbackReason);

/// <summary>
/// Diagrams to think about a business (blocks and arrows), filed under a business or a topic, private to their owner,
/// and a conversation with the user's language model about the selected part.
/// </summary>
[ApiController]
[Route("api/boards")]
[Authorize]
public partial class BoardsController(AppDbContext db, JobAnalyzers analyzers, LeadSearchService search, ILogger<BoardsController> log) : ControllerBase
{
    public const int MaxTitle = 150;
    public const int MaxData = 300_000;
    public const int MaxNodes = 300;
    public const int MaxEdges = 600;
    public const int MaxQuestion = 2000;
    public const int MaxSelection = 4000;
    public const int MaxTurns = 16;
    public const int MaxTurn = 8000;
    /// <summary>How much of the whole board goes to the model as context.</summary>
    public const int MaxOutline = 8000;

    private string CurrentUserId =>
        User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)!;

    private IQueryable<Board> Mine => db.Boards.Where(b => b.UserId == CurrentUserId);

    [HttpGet]
    public async Task<ActionResult<List<BoardSummaryDto>>> List([FromQuery] Guid? prospectId, [FromQuery] string? topic, CancellationToken ct)
    {
        var query = Mine.AsNoTracking();
        if (prospectId is { } pid) query = query.Where(b => b.ProspectId == pid);
        if (CleanTopic(topic) is { } t) query = query.Where(b => b.Topic != null && b.Topic.ToLower() == t.ToLower());
        var boards = await query.OrderByDescending(b => b.UpdatedAt).Take(200)
            .Select(b => new { b.Id, b.Title, b.ProspectId, ProspectName = b.Prospect != null ? b.Prospect.Name : null, b.Topic, b.Data, b.UpdatedAt })
            .ToListAsync(ct);
        return boards.Select(b => new BoardSummaryDto(b.Id, b.Title, b.ProspectId, b.ProspectName, b.Topic, CountNodes(b.Data), b.UpdatedAt)).ToList();
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<BoardDto>> Get(Guid id, CancellationToken ct)
    {
        var board = await Mine.AsNoTracking().Include(b => b.Prospect).FirstOrDefaultAsync(b => b.Id == id, ct);
        return board is null ? NotFound() : ToDto(board);
    }

    [HttpPost]
    public async Task<ActionResult<BoardDto>> Create(SaveBoardRequest request, CancellationToken ct)
    {
        var board = new Board { UserId = CurrentUserId };
        if (await Apply(board, request, creating: true, ct) is { } error) return error;
        db.Boards.Add(board);
        await db.SaveChangesAsync(ct);
        await db.Entry(board).Reference(b => b.Prospect).LoadAsync(ct);
        return CreatedAtAction(nameof(Get), new { id = board.Id }, ToDto(board));
    }

    /// <summary>Saves the title, the filing and (when given) the drawing. The page saves the drawing a moment after each change.</summary>
    [HttpPut("{id:guid}")]
    public async Task<ActionResult<BoardDto>> Update(Guid id, SaveBoardRequest request, CancellationToken ct)
    {
        var board = await Mine.FirstOrDefaultAsync(b => b.Id == id, ct);
        if (board is null) return NotFound();
        if (await Apply(board, request, creating: false, ct) is { } error) return error;
        board.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await db.Entry(board).Reference(b => b.Prospect).LoadAsync(ct);
        return ToDto(board);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var board = await Mine.FirstOrDefaultAsync(b => b.Id == id, ct);
        if (board is null) return NotFound();
        db.Boards.Remove(board);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>
    /// Asks the user's model (Settings → "Check the order", free Groq by default) about the selected part, with the
    /// whole board as context. Nothing is stored: the page keeps the conversation and can save an answer as a note.
    /// </summary>
    [HttpPost("{id:guid}/discuss")]
    public async Task<ActionResult<DiscussDto>> Discuss(Guid id, DiscussRequest request, CancellationToken ct)
    {
        var board = await Mine.AsNoTracking().Include(b => b.Prospect).FirstOrDefaultAsync(b => b.Id == id, ct);
        if (board is null) return NotFound();
        var question = (request.Question ?? "").Trim();
        if (question.Length == 0) return BadRequest(new { message = "Write a question first." });
        if (question.Length > MaxQuestion) return BadRequest(new { message = $"The question can be up to {MaxQuestion} characters." });
        var selection = (request.Selection ?? "").Trim();
        if (selection.Length > MaxSelection) return BadRequest(new { message = "Too much is selected: choose fewer blocks." });
        var history = request.History ?? [];
        if (history.Count > MaxTurns) return BadRequest(new { message = "The conversation is long: start a new one (the answers you saved stay in notes)." });
        if (history.Any(t => t.Text is null || t.Text.Length > MaxTurn || t.Role is not ("user" or "assistant")))
            return BadRequest(new { message = "The conversation could not be read: start a new one." });

        var turns = history.Select(t => new ChatTurn(t.Role, t.Text)).ToList();
        turns.Add(new ChatTurn("user", selection.Length == 0 ? question : $"Selected on the board:\n{selection}\n\nMy question: {question}"));
        var system = SystemPrompt(board);

        var (main, fallback) = await JobAnalysisModels.ForUserAsync(analyzers, await search.GetSettingsAsync(CurrentUserId, ct), ct);
        try
        {
            var (answer, by, from, reason) = await JobAnalysisModels.AskAsync(m => m.Analyzer.ChatAsync(system, turns, m.Model, ct), main, fallback, log, "Board discussion");
            return new DiscussDto(answer, by.Model, by.Analyzer.Provider, from, reason);
        }
        catch (JobAnalysisException ex)
        {
            return BadRequest(new { message = "The model did not answer: " + ex.Message + "." });
        }
    }

    /// <summary>The mentor's instructions with the whole board as context.</summary>
    public static string SystemPrompt(Board board)
    {
        var about = board.Prospect is { } p ? $"the business “{p.Name}”" : board.Topic is { } t ? $"the topic “{t}”" : "a business";
        return $"""
            You are a demanding mentor of a beginner business consultant in Israel who also builds IT solutions for small businesses.
            He draws diagrams to understand how a business works and where it loses time and money, then discusses parts of them with you.
            Rules:
            - Answer in the language of his question. Be short and concrete: lists, no introductions. Format with simple Markdown: **bold** short headings, "-" or "1." lists.
            - Separate what is known from guesses. Mark guesses as guesses.
            - No numbers he did not give you: no percentages, prices, time savings, conversion rates or statistics, not even as a guess or a range.
              Where a number matters, say which number to measure or to ask the owner for (for example "what share of booked patients do not come?"). Israeli prices and laws must be checked.
            - Ask the uncomfortable questions an experienced consultant would ask, and say what to check with the owner (questions in the spirit of "The Mom Test": about past facts, not opinions).
            - Point out missing steps, weak spots and where money or clients may be lost. Suggest simple solutions first (a change in how people work, a script, a checklist); software only when it pays off.
            - He builds the software himself: his own CRM, booking and reminders through WhatsApp or Telegram bots, web forms, simple dashboards and automations.
              When software helps, describe what he could build or set up for this business and the smallest first version of it.
              Do not recommend other companies' products (Bitrix24, amoCRM, HubSpot, ready-made booking services and the like) unless he asks to compare.
            - Blocks marked [problem] are weak spots he noticed, [idea] are solutions, [question] are open questions.

            The diagram “{board.Title}” is about {about}. The whole diagram:
            {Outline(board.Data)}
            """;
    }

    /// <summary>The board as text: each block, then each arrow "from → to (label)". Cut to <see cref="MaxOutline"/> characters.</summary>
    public static string Outline(string data)
    {
        try
        {
            using var doc = JsonDocument.Parse(data);
            var labels = new Dictionary<string, string>();
            var sb = new StringBuilder("Blocks:\n");
            if (doc.RootElement.TryGetProperty("nodes", out var nodes))
                foreach (var n in nodes.EnumerateArray())
                {
                    var id = n.TryGetProperty("id", out var i) ? i.ToString() : "";
                    var d = n.TryGetProperty("data", out var dd) ? dd : default;
                    var label = d.ValueKind == JsonValueKind.Object && d.TryGetProperty("label", out var l) ? Spaces().Replace(l.ToString(), " ").Trim() : "";
                    var tone = d.ValueKind == JsonValueKind.Object && d.TryGetProperty("tone", out var tn) ? tn.ToString() : "";
                    labels[id] = label;
                    sb.Append("- ").Append(label.Length == 0 ? "(empty)" : label);
                    if (tone is "problem" or "idea" or "question") sb.Append(" [").Append(tone).Append(']');
                    sb.Append('\n');
                }
            sb.Append("Arrows:\n");
            if (doc.RootElement.TryGetProperty("edges", out var edges))
                foreach (var e in edges.EnumerateArray())
                {
                    string Of(string key) => e.TryGetProperty(key, out var v) && labels.TryGetValue(v.ToString(), out var x) ? x : "?";
                    sb.Append("- ").Append(Of("source")).Append(" → ").Append(Of("target"));
                    if (e.TryGetProperty("label", out var el) && el.ValueKind == JsonValueKind.String && el.GetString() is { Length: > 0 } text)
                        sb.Append(" (").Append(Spaces().Replace(text, " ").Trim()).Append(')');
                    sb.Append('\n');
                }
            var outline = sb.ToString();
            return outline.Length <= MaxOutline ? outline : outline[..MaxOutline] + "\n…(cut)";
        }
        catch (JsonException)
        {
            return "(could not be read)";
        }
    }

    private async Task<ActionResult?> Apply(Board board, SaveBoardRequest r, bool creating, CancellationToken ct)
    {
        var title = Spaces().Replace((r.Title ?? "").Trim(), " ");
        if (title.Length == 0) return BadRequest(new { message = "Give the diagram a name." });
        if (title.Length > MaxTitle) return BadRequest(new { message = $"The name can be up to {MaxTitle} characters." });

        if (r.Data is { } data && data.ValueKind != JsonValueKind.Undefined && data.ValueKind != JsonValueKind.Null)
        {
            if (CheckData(data) is { } problem) return BadRequest(new { message = problem });
            board.Data = data.GetRawText();
        }
        else if (creating)
            board.Data = "{\"nodes\":[],\"edges\":[]}";

        if (r.ProspectId is { } pid && !await db.Prospects.AnyAsync(p => p.Id == pid, ct))
            return BadRequest(new { message = "That business no longer exists." });
        var topic = CleanTopic(r.Topic);
        if (topic is { Length: > NotesController.MaxTopic }) return BadRequest(new { message = $"A topic can be up to {NotesController.MaxTopic} characters." });
        if (topic is not null)
        {
            // The user's existing spelling of the topic wins (shared with the notes)
            var lower = topic.ToLower();
            topic = await db.Notes.Where(n => n.UserId == CurrentUserId && n.Topic != null && n.Topic.ToLower() == lower).Select(n => n.Topic).FirstOrDefaultAsync(ct)
                    ?? await Mine.Where(b => b.Topic != null && b.Topic.ToLower() == lower).Select(b => b.Topic).FirstOrDefaultAsync(ct)
                    ?? topic;
        }
        board.Title = title;
        board.ProspectId = r.ProspectId;
        board.Topic = topic;
        return null;
    }

    /// <summary>A problem with the drawing in words, or null when it can be stored.</summary>
    public static string? CheckData(JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object
            || !data.TryGetProperty("nodes", out var nodes) || nodes.ValueKind != JsonValueKind.Array
            || !data.TryGetProperty("edges", out var edges) || edges.ValueKind != JsonValueKind.Array)
            return "The diagram could not be read.";
        if (nodes.GetArrayLength() > MaxNodes) return $"A diagram can have up to {MaxNodes} blocks: split it in two.";
        if (edges.GetArrayLength() > MaxEdges) return $"A diagram can have up to {MaxEdges} arrows: split it in two.";
        if (data.GetRawText().Length > MaxData) return "The diagram is too big to save: split it in two.";
        return null;
    }

    private static int CountNodes(string data)
    {
        try
        {
            using var doc = JsonDocument.Parse(data);
            return doc.RootElement.TryGetProperty("nodes", out var n) && n.ValueKind == JsonValueKind.Array ? n.GetArrayLength() : 0;
        }
        catch (JsonException)
        {
            return 0;
        }
    }

    private static string? CleanTopic(string? topic) =>
        string.IsNullOrWhiteSpace(topic) ? null : Spaces().Replace(topic.Trim(), " ");

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    private static BoardDto ToDto(Board b)
    {
        using var doc = JsonDocument.Parse(b.Data);
        return new BoardDto(b.Id, b.Title, doc.RootElement.Clone(), b.ProspectId, b.Prospect?.Name, b.Topic, b.CreatedAt, b.UpdatedAt);
    }
}
