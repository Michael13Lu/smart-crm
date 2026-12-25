using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;

namespace SmartCRM.API.Controllers;

/// <summary>
/// The MCP tools for the brainstorm boards of characteristics: get_brainstorm reads a board, propose_characteristics puts
/// candidate cards on it, add_card_argument argues for or against one. An assistant never accepts or rejects a card:
/// the user does that on the site, and only an accepted card becomes a characteristic. Same rules as the site (TraitIdeaRules).
/// </summary>
public partial class McpController
{
    public const int MaxProposed = 6;

    private static IEnumerable<JsonObject> BrainstormTools() =>
    [
        Tool("get_brainstorm", "Read a brainstorm board",
            "The brainstorm board of characteristics for one group of businesses (or for all businesses): the characteristics " +
            "these businesses already have, and every candidate card with why it matters, how to check it, its status " +
            "(proposed, discussing, accepted, rejected with the user's reason) and the arguments for and against. " +
            "Also lists every board with how many cards are open. Read it before proposing or arguing.",
            readOnly: true,
            ("group", Text("The group's name; without it, the board of all businesses."), false)),
        Tool("propose_characteristics", "Propose characteristics",
            $"Puts up to {MaxProposed} candidate cards on a brainstorm board for the user to discuss, accept or reject on the site. " +
            "Nothing becomes a characteristic until the user accepts it. A good card changes what the user does (what to offer, " +
            "whom to contact first or skip), can be checked from outside or in the first call, and is one clear fact. " +
            "Give weight and pointsFor when an answer means the business needs the user. " +
            "A name already on the board (rejected ones too) or already a characteristic is skipped with the reason: " +
            "never propose a rejected card again unless the user asks.",
            readOnly: false,
            ("group", Text("The group's name; without it, the board of all businesses."), false),
            ("cards", new JsonObject
            {
                ["type"] = "array", ["minItems"] = 1, ["maxItems"] = MaxProposed,
                ["items"] = new JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = new JsonObject
                    {
                        ["name"] = Text($"Its name, up to {ProspectTrait.MaxName} characters, in the user's language."),
                        ["kind"] = Choice("yes_no (default), number, text, or choice.", ProspectTraitRules.KindNames),
                        ["options"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" }, ["description"] = "The answers of a choice, at least two." },
                        ["why"] = Text($"Why it matters: what the user would do differently. Up to {TraitIdea.MaxWhy} characters."),
                        ["howToCheck"] = Text($"Where to check it (Google Maps, website, Instagram, a call). Up to {TraitIdea.MaxHowToCheck} characters."),
                        ["weight"] = Number($"The points it gives to a business's need, 1–{ProspectTrait.MaxWeight}, compared with the other cards. A suggestion: the user decides."),
                        ["pointsFor"] = PointsForSchema(),
                    },
                    ["required"] = new JsonArray("name", "why"),
                },
                ["description"] = "The cards.",
            }, true)),
        Tool("add_card_argument", "Argue about a card",
            "Adds an argument for or against a card on a brainstorm board, or a remark (e.g. it overlaps another card, or how " +
            "to check it better). It is signed with the key's name. Say something new: read the card's arguments first.",
            readOnly: false,
            ("cardId", Text("The card's id from get_brainstorm."), true),
            ("stance", Choice("for, against, or note (default).", "for", "against", "note"), false),
            ("text", Text($"The argument, up to {TraitIdeaComment.MaxText} characters, in the user's language."), true)),
    ];

    // ── get_brainstorm ────────────────────────────────────────────

    private async Task<object> GetBrainstorm(JsonObject a, CancellationToken ct)
    {
        Guid? groupId = Str(a, "group") is { } g ? (await GroupNamed(g, ct)).Id : null;
        var board = await TraitIdeasController.LoadBoardAsync(db, groupId, ct) ?? throw new ToolProblem("No such group.");
        var boards = await TraitIdeasController.BoardsAsync(db, ct);
        return new
        {
            board = board.Title, businesses = board.Businesses,
            characteristics = board.Characteristics.Select(t => new
            {
                name = t.Name, kind = t.Kind, options = t.Kind == "choice" ? t.Options : null,
                forWhom = t.GroupId is null ? "all businesses" : "this group", businesses = t.Applies, @checked = t.Checked,
                weight = t.Weight > 0 ? t.Weight : (int?)null, pointsFor = t.Weight > 0 ? t.PointsFor : null,
            }),
            cards = board.Ideas.Select(i => new
            {
                id = i.Id, name = i.Name, kind = i.Kind, options = i.Kind == "choice" ? i.Options : null, why = i.Why, howToCheck = i.HowToCheck,
                weight = i.Weight > 0 ? i.Weight : (int?)null, pointsFor = i.Weight > 0 ? i.PointsFor : null,
                status = i.Status, reason = i.Reason, characteristicDeleted = i.TraitDeleted ? true : (bool?)null,
                proposedBy = i.ProposedBy, decidedBy = i.DecidedBy,
                arguments = i.Comments.Select(c => new { stance = c.Stance, text = c.Text, by = c.AuthorName, at = c.CreatedAt }),
            }),
            otherBoards = boards.Where(b => b.GroupId != groupId).Select(b => new { board = b.Title, businesses = b.Businesses, open = b.Open, accepted = b.Accepted, rejected = b.Rejected }),
            note = board.Ideas.Count == 0
                ? "No cards yet: propose_characteristics puts the first ones on the board."
                : "Only the user accepts or rejects cards (on the site). Respect the reasons of rejected cards.",
        };
    }

    // ── propose_characteristics ───────────────────────────────────

    private async Task<object> ProposeCharacteristics(Caller c, JsonObject a, CancellationToken ct)
    {
        Require(c.Businesses, "add or change businesses");
        RequireEditor(c, "propose characteristics");
        Guid? groupId = Str(a, "group") is { } g ? (await GroupNamed(g, ct)).Id : null;
        if (a["cards"] is not JsonArray list || list.Count == 0) throw new ToolProblem("Give cards: a list of {name, kind, why, howToCheck}.");
        if (list.Count > MaxProposed) throw new ToolProblem($"Up to {MaxProposed} cards at once: propose the strongest ones.");
        var cards = list.Select(x => x as JsonObject ?? throw new ToolProblem("Each card is an object: {name, kind, why, howToCheck}.")).ToList();
        await CheckDailyLimit(c, cards.Count, ct);

        var board = groupId is null ? "All businesses" : (await db.ProspectGroups.AsNoTracking().FirstAsync(x => x.Id == groupId, ct)).Name;
        var added = new List<object>();
        var skipped = new List<object>();
        foreach (var card in cards)
        {
            var name = Str(card, "name");
            var options = card["options"] is JsonArray o ? o.Select(x => x?.GetValueKind() == System.Text.Json.JsonValueKind.String ? x.GetValue<string>() : "").ToList() : null;
            var error = name is null ? "it has no name" : Str(card, "why") is null ? "say why it matters (why)" : null;
            TraitIdea? idea = null;
            int weight = 0;
            List<string>? pointsFor = null;
            if (error is null)
            {
                try { (weight, pointsFor) = PointsArg(card); }
                catch (ToolProblem e) { error = e.Message; }
            }
            if (error is null)
                (idea, error) = await TraitIdeaRules.CreateAsync(db, new NewTraitIdea(name, Str(card, "kind"), options, Str(card, "why"), Str(card, "howToCheck"), weight, pointsFor),
                    groupId, Signature(c), byAssistant: true, null, null, ct);
            if (idea is null) { skipped.Add(new { name, problem = error }); continue; }
            Audit(c, "propose_characteristics", "card", idea.Id, idea.Name, $"proposed on the board {board}");
            added.Add(new { id = idea.Id, name = idea.Name, kind = ProspectTraitRules.KindName(idea.Kind), weight = idea.Weight > 0 ? idea.Weight : (int?)null });
        }
        if (added.Count > 0) await db.SaveChangesAsync(ct);
        return new
        {
            board, added, skipped,
            note = added.Count > 0 ? "They wait on the board: the user accepts or rejects them on the site (Prospects → Characteristics → Brainstorm)." : null,
        };
    }

    // ── add_card_argument ─────────────────────────────────────────

    private async Task<object> AddCardArgument(Caller c, JsonObject a, CancellationToken ct)
    {
        Require(c.Businesses, "add or change businesses");
        RequireEditor(c, "argue on the brainstorm board");
        var id = GuidArg(a, "cardId") ?? throw new ToolProblem("Give cardId from get_brainstorm.");
        if (TraitIdeaRules.Stance(Str(a, "stance")) is not { } stance) throw new ToolProblem("stance is for, against or note.");
        var idea = await db.TraitIdeas.FirstOrDefaultAsync(i => i.Id == id, ct) ?? throw new ToolProblem("No card with that id: see get_brainstorm.");
        await CheckDailyLimit(c, 1, ct);
        if (TraitIdeaRules.AddComment(db, idea, stance, Str(a, "text"), Signature(c), byAssistant: true) is { } bad) throw new ToolProblem(bad);
        Audit(c, "add_card_argument", "card", idea.Id, idea.Name, $"{stance.ToString().ToLowerInvariant()}: {Str(a, "text")}");
        await db.SaveChangesAsync(ct);
        var count = await db.TraitIdeaComments.CountAsync(x => x.IdeaId == id, ct);
        return new { cardId = idea.Id, card = idea.Name, status = idea.Status.ToString().ToLowerInvariant(), arguments = count };
    }
}
