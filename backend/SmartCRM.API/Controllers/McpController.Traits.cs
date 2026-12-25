using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;

namespace SmartCRM.API.Controllers;

/// <summary>
/// The MCP tools for the user's characteristics of businesses: list_characteristics, add_characteristic and
/// set_characteristics. search_businesses and get_business use them too. Same rules as on the site (ProspectTraitRules).
/// </summary>
public partial class McpController
{
    private const int MaxTraitValues = 50;

    private static IEnumerable<JsonObject> TraitTools() =>
    [
        Tool("list_characteristics", "List characteristics",
            "The characteristics the user describes businesses with (e.g. Parking, Works on Saturday, Staff): their kind " +
            "(yes_no, number, text, choice with options), who has them (all businesses or one group), how many businesses have " +
            "them and how many are checked. weight and pointsFor: the points it gives to a business's need, and for which answers. A business's own one-off characteristics come with get_business.",
            readOnly: true,
            ("group", Text("Only those a business of this group has (for all businesses and the group's own)."), false)),
        Tool("add_characteristic", "Add a characteristic",
            "For one business only (businessId): adds it at once. For a group or for all businesses: the user decides, so it goes " +
            "on that brainstorm board as a card (proposed) for the user to accept or reject on the site; set_characteristics " +
            "works with it once accepted. If the same characteristic exists already, returns it (alreadyExists); if such a card " +
            "is on the board, returns the card with its status (a rejected one with the user's reason: do not insist).",
            readOnly: false,
            ("name", Text($"Its name, up to {ProspectTrait.MaxName} characters, e.g. Parking."), true),
            ("kind", Choice("yes_no (default), number, text, or choice.", ProspectTraitRules.KindNames), false),
            ("options", new JsonObject
            {
                ["type"] = "array", ["maxItems"] = ProspectTrait.MaxOptions, ["items"] = new JsonObject { ["type"] = "string" },
                ["description"] = "The answers of a choice, at least two.",
            }, false),
            ("group", Text("Only for this group's businesses, by name."), false),
            ("businessId", Text("Only for this one business."), false),
            ("weight", Number($"For a card: the points it gives to a business's need, 1–{ProspectTrait.MaxWeight}. A suggestion: the user decides."), false),
            ("pointsFor", PointsForSchema(), false),
            ("why", Text($"For a card: why it matters, what the user would do differently. Up to {TraitIdea.MaxWhy} characters."), false),
            ("howToCheck", Text($"For a card: where to check it. Up to {TraitIdea.MaxHowToCheck} characters."), false)),
        Tool("set_characteristics", "Set characteristics of a business",
            $"Marks what one business has, up to {MaxTraitValues} characteristics at once, by name: yes/no, a number, a text, " +
            "or one of the options. null makes one \"not checked\" again. Mark only what you actually saw, and say where (source): " +
            "unknown stays not checked, which is not \"no\". Not finding something (a site, a social page) is not \"no\" either: leave it not " +
            "checked and write where you looked with add_note; \"no\" needs something you saw or the owner's own words. The user sees your values marked as the assistant's until confirmed; " +
            "a value the user marked himself is kept (keptByUser). All values are checked first: if one is wrong, nothing changes.",
            readOnly: false,
            ("businessId", Text("The business."), true),
            ("values", new JsonObject
            {
                ["type"] = "object", ["additionalProperties"] = new JsonObject { ["type"] = new JsonArray("string", "number", "boolean", "null") },
                ["description"] = "Characteristic name → value, e.g. {\"Parking\": \"yes\", \"Staff\": 4}.",
            }, true),
            ("source", Text($"Where you saw them, e.g. \"the website, contact page\" or \"Google Maps hours\". Up to {ProspectTraitValue.MaxSource} characters. Needed for every value unless sources gives it."), false),
            ("sources", new JsonObject
            {
                ["type"] = "object", ["additionalProperties"] = new JsonObject { ["type"] = "string" },
                ["description"] = "Characteristic name → where you saw that one, when they differ.",
            }, false)),
        Tool("get_check_queue", "Characteristics to check",
            "Which businesses still have characteristics not checked, with what you need to check them: each characteristic's " +
            "kind, why it matters and how to check it (from its brainstorm card), and each business's website, social page, " +
            "Google Maps link, phone and what is not checked yet. Businesses that asked not to be contacted are left out. " +
            "Then set_characteristics with source.",
            readOnly: true,
            ("group", Text("Only this group's businesses (by name)."), false),
            ("characteristic", Text("Only this characteristic (by name)."), false),
            ("limit", Number($"How many businesses, 1–{MaxListed} (default 20)."), false)),
    ];

    // ── list_characteristics ──────────────────────────────────────

    private async Task<object> ListCharacteristics(JsonObject a, CancellationToken ct)
    {
        var list = await ProspectTraitsController.ListAsync(db, includeOwn: false, ct);
        if (Str(a, "group") is { } name)
        {
            var group = await GroupNamed(name, ct);
            list = list.Where(t => t.GroupId is null || t.GroupId == group.Id).ToList();
        }
        var own = await db.ProspectTraits.CountAsync(t => t.ProspectId != null, ct);
        return new
        {
            count = list.Count,
            characteristics = list.Select(t => new
            {
                id = t.Id, name = t.Name, kind = t.Kind, options = t.Kind == "choice" ? t.Options : null,
                forWhom = t.GroupName is null ? "all businesses" : $"group {t.GroupName}", businesses = t.Applies, @checked = t.Checked,
                weight = t.Weight > 0 ? t.Weight : (int?)null, pointsFor = t.Weight > 0 ? t.PointsFor : null,
            }),
            businessOnly = own,
            note = list.Count == 0 ? "No characteristics yet: add_characteristic makes one." : null,
        };
    }

    // ── add_characteristic ────────────────────────────────────────

    private async Task<object> AddCharacteristic(Caller c, JsonObject a, CancellationToken ct)
    {
        Require(c.Businesses, "add or change businesses");
        RequireEditor(c, "add characteristics");
        var name = Str(a, "name") ?? throw new ToolProblem("Give the characteristic a name.");
        var kind = Str(a, "kind") ?? "yes_no";
        var options = a["options"] switch
        {
            null => null,
            JsonArray arr => arr.Select(x => x is JsonValue v && v.TryGetValue<string>(out var s) ? s : throw new ToolProblem("options must be texts.")).ToList(),
            _ => throw new ToolProblem("options must be a list of texts."),
        };
        Guid? groupId = Str(a, "group") is { } g ? (await GroupNamed(g, ct)).Id : null;
        var businessId = GuidArg(a, "businessId");
        if (businessId is not null && groupId is not null) throw new ToolProblem("A characteristic is for a group or for one business, not both.");
        if (businessId is { } b && !await db.Prospects.AnyAsync(p => p.Id == b, ct)) throw new ToolProblem("No business with that id.");
        var (weight, pointsFor) = PointsArg(a);
        if (businessId is null)
            return await ProposeOne(c, new NewTraitIdea(name, kind, options, Str(a, "why"), Str(a, "howToCheck"), weight, pointsFor), groupId, ct);
        if (weight > 0) throw new ToolProblem("Points are the user's decision: propose them on a card for a group or for all businesses, or add it without weight.");

        var before = await db.ProspectTraits.Select(t => t.Id).ToListAsync(ct);
        await CheckDailyLimit(c, 1, ct);
        var (trait, error) = await ProspectTraitsController.CreateAsync(db, name, kind, options, null, businessId, null, ct, returnSame: true);
        if (error is not null) throw new ToolProblem(error);
        var created = !before.Contains(trait!.Id);
        if (created)
        {
            Audit(c, "add_characteristic", "characteristic", trait.Id, trait.Name, "added " + ProspectTraitsController.Where(
                await db.ProspectTraits.AsNoTracking().Include(t => t.Group).Include(t => t.Prospect).FirstAsync(t => t.Id == trait.Id, ct)));
            await db.SaveChangesAsync(ct);
        }
        return Existing(trait, kind, created);
    }

    private static object Existing(ProspectTrait trait, string kind, bool created) => new
    {
        id = trait.Id, name = trait.Name, kind = ProspectTraitRules.KindName(trait.Kind),
        options = trait.Kind == TraitKind.Choice ? trait.Options : null, scope = ProspectTraitRules.Scope(trait),
        created, alreadyExists = !created,
        note = created ? null : trait.Kind != ProspectTraitRules.ParseKind(kind)
            ? $"It already exists as {ProspectTraitRules.KindName(trait.Kind)}: the user changes its kind in the app."
            : "It already exists: nothing new was made.",
    };

    /// <summary>A characteristic for a group or for all businesses: the existing one, the card on its board, or a new card.</summary>
    private async Task<object> ProposeOne(Caller c, NewTraitIdea wanted, Guid? groupId, CancellationToken ct)
    {
        var (name, kind) = (wanted.Name!, wanted.Kind!);
        if (TraitIdeaRules.Check(wanted, out _, out _, out _, out _) is { } bad) throw new ToolProblem(bad);
        if (await ProspectTraitRules.SameNameAsync(db, name, groupId, null, null, ct) is { } same)
        {
            if (same.GroupId != groupId || same.ProspectId is not null)
                throw new ToolProblem($"There is already a characteristic “{same.Name}” ({ProspectTraitsController.Where(same)}) that the same businesses would have.");
            return Existing(same, kind, created: false);
        }
        var board = groupId is null ? "All businesses" : (await db.ProspectGroups.AsNoTracking().FirstAsync(x => x.Id == groupId, ct)).Name;
        if (await TraitIdeaRules.NamedAsync(db, name, groupId, null, ct) is { } card)
            return Card(card, board, alreadyOnBoard: true, card.Status == TraitIdeaStatus.Rejected
                ? $"The user rejected it: {card.Reason}. Do not propose it again unless the user asks."
                : "It is already on the board, waiting for the user's decision.");

        await CheckDailyLimit(c, 1, ct);
        var (idea, error) = await TraitIdeaRules.CreateAsync(db, wanted, groupId, Signature(c), byAssistant: true, null, null, ct);
        if (error is not null) throw new ToolProblem(error);
        Audit(c, "add_characteristic", "card", idea!.Id, idea.Name, $"proposed on the board {board}");
        await db.SaveChangesAsync(ct);
        return Card(idea, board, alreadyOnBoard: false,
            "Put on the brainstorm board as a proposal: it becomes a characteristic when the user accepts it on the site. " +
            "Until then set_characteristics cannot use it.");
    }

    private static object Card(TraitIdea i, string board, bool alreadyOnBoard, string note) => new
    {
        proposed = true, alreadyOnBoard, cardId = i.Id, name = i.Name, kind = ProspectTraitRules.KindName(i.Kind), board,
        status = i.Status.ToString().ToLowerInvariant(), reason = i.Reason, created = false, note,
    };

    // ── set_characteristics ───────────────────────────────────────

    private async Task<object> SetCharacteristics(Caller c, JsonObject a, CancellationToken ct)
    {
        Require(c.Businesses, "add or change businesses");
        RequireEditor(c, "mark characteristics of businesses");
        var id = GuidArg(a, "businessId") ?? throw new ToolProblem("Give businessId.");
        if (a["values"] is not JsonObject given || given.Count == 0)
            throw new ToolProblem("Give values: characteristic name → value, e.g. {\"Parking\": \"yes\"}.");
        if (given.Count > MaxTraitValues) throw new ToolProblem($"Up to {MaxTraitValues} characteristics at once.");
        var p = await db.Prospects.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new ToolProblem("No business with that id.");
        var traits = await ProspectTraitRules.For(db.ProspectTraits.AsNoTracking(), p.Id, p.GroupId).ToListAsync(ct);
        var source = Str(a, "source");
        var sources = a["sources"] switch
        {
            null => new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
            JsonObject o => o.ToDictionary(x => x.Key.Trim(), x => x.Value is JsonValue v && v.TryGetValue<string>(out var t) ? t.Trim() : "", StringComparer.OrdinalIgnoreCase),
            _ => throw new ToolProblem("sources must be an object: characteristic name → where you saw it."),
        };

        // Check everything first: one wrong value changes nothing
        var problems = new List<string>();
        var wanted = new List<(ProspectTrait Trait, string? Value, string? Source)>();
        foreach (var (name, node) in given)
        {
            var trait = traits.FirstOrDefault(t => string.Equals(t.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));
            if (trait is null) { problems.Add($"“{name}”: this business has no such characteristic"); continue; }
            var raw = node switch
            {
                null => null,
                JsonValue v when v.GetValueKind() == JsonValueKind.String => v.GetValue<string>(),
                JsonValue v when v.GetValueKind() == JsonValueKind.True => "yes",
                JsonValue v when v.GetValueKind() == JsonValueKind.False => "no",
                JsonValue v when v.GetValueKind() == JsonValueKind.Number => v.GetValue<decimal>().ToString(CultureInfo.InvariantCulture),
                _ => "\u0000",
            };
            var (value, error) = raw == "\u0000" ? (null, $"“{trait.Name}” needs a text, number, true/false or null.") : ProspectTraitRules.Normalize(trait, raw);
            var seen = sources.GetValueOrDefault(name.Trim()) is { Length: > 0 } own ? own : source;
            if (error is null && value is not null && seen is null) error = $"“{trait.Name}”: say where you saw it (source)";
            if (error is null && seen is { Length: > ProspectTraitValue.MaxSource }) error = $"“{trait.Name}”: the source can be up to {ProspectTraitValue.MaxSource} characters";
            if (error is not null) problems.Add(error);
            else wanted.Add((trait, value, seen));
        }
        if (problems.Count > 0)
            throw new ToolProblem("Nothing changed. " + string.Join("; ", problems) +
                                  $". Its characteristics: {(traits.Count == 0 ? "none yet (add_characteristic)" : string.Join(", ", traits.Select(t => t.Name)))}.");

        await CheckDailyLimit(c, 1, ct);
        var before = await db.ProspectTraitValues.AsNoTracking().Where(v => v.ProspectId == id).ToDictionaryAsync(v => v.TraitId, ct);
        var changes = new List<string>();
        var kept = new List<string>();
        foreach (var (trait, value, seen) in wanted)
        {
            // What the user marked himself stays: the assistant tells him instead
            if (before.GetValueOrDefault(trait.Id) is { ByAssistant: false } mine && mine.Value != value)
            {
                kept.Add($"{trait.Name}: the user marked {mine.Value}");
                continue;
            }
            if (await ProspectTraitRules.SetAsync(db, id, trait.Id, value, Signature(c), ct, byAssistant: true, source: seen))
                changes.Add($"{trait.Name}: {before.GetValueOrDefault(trait.Id)?.Value ?? "not checked"} → {value ?? "not checked"}");
        }
        if (changes.Count > 0)
        {
            p.UpdatedAt = DateTime.UtcNow;
            Audit(c, "set_characteristics", "business", p.Id, p.Name, string.Join("; ", changes));
        }
        await db.SaveChangesAsync(ct); // a source seen again is saved even when no value changed
        if (changes.Count > 0) await ProspectPoints.RecalcAsync(db, [id], ct);
        var points = (await ProspectPoints.ForAsync(db, [id], ct)).GetValueOrDefault(id);
        var now = await ProspectTraitRules.ForBusinessAsync(db, id, p.GroupId, ct);
        return new
        {
            businessId = p.Id, business = p.Name, changes, keptByUser = kept.Count > 0 ? kept : null,
            @checked = now.Count(t => t.Value is not null), total = now.Count,
            notChecked = now.Where(t => t.Value is null).Select(t => t.Name),
            points = PointsOf(points), score = p.Score,
            note = kept.Count > 0 ? "The user marked these himself: tell him what you saw instead of changing them." : null,
        };
    }

    // ── get_check_queue ───────────────────────────────────────────

    private async Task<object> GetCheckQueue(JsonObject a, CancellationToken ct)
    {
        var group = Str(a, "group") is { } g ? await GroupNamed(g, ct) : null;
        var limit = Limit(a);
        var traits = await db.ProspectTraits.AsNoTracking().Where(t => t.ProspectId == null && (group == null || t.GroupId == null || t.GroupId == group.Id))
            .OrderByDescending(t => t.Weight).ThenBy(t => t.SortOrder).ThenBy(t => t.Name).ToListAsync(ct);
        if (Str(a, "characteristic") is { } name)
        {
            traits = traits.Where(t => string.Equals(t.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
            if (traits.Count == 0) throw new ToolProblem($"No characteristic \"{name}\"{(group is null ? "" : $" for the group {group.Name}")}: see list_characteristics.");
        }
        if (traits.Count == 0)
            return new { remaining = 0, characteristics = Array.Empty<object>(), businesses = Array.Empty<object>(),
                         note = "No characteristics yet: they are brainstormed first (get_brainstorm, propose_characteristics) and accepted by the user." };

        var ids = traits.Select(t => t.Id).ToList();
        var cards = await db.TraitIdeas.AsNoTracking().Where(i => i.TraitId != null && ids.Contains(i.TraitId.Value))
            .Select(i => new { TraitId = i.TraitId!.Value, i.Why, i.HowToCheck }).ToListAsync(ct);
        var prospects = await db.Prospects.AsNoTracking().Where(p => !p.DoNotContact && (group == null || p.GroupId == group.Id))
            .Select(p => new
            {
                p.Id, p.Name, p.GroupId, p.City, p.Address, p.Status, p.Website, p.SocialUrl, p.Phone, p.PlaceId, p.Rating, p.ReviewCount,
                Done = p.TraitValues.Where(v => ids.Contains(v.TraitId)).Select(v => v.TraitId).ToList(),
            }).ToListAsync(ct);

        var rows = prospects.Select(p =>
            {
                var theirs = traits.Where(t => t.GroupId is null || t.GroupId == p.GroupId).ToList();
                return (P: p, Missing: theirs.Where(t => !p.Done.Contains(t.Id)).Select(t => t.Name).ToList(), Total: theirs.Count);
            })
            .Where(r => r.Missing.Count > 0)
            .OrderByDescending(r => r.Missing.Count).ThenBy(r => r.P.Name).ToList();
        return new
        {
            remaining = rows.Count,
            characteristics = traits.Select(t =>
            {
                var card = cards.FirstOrDefault(x => x.TraitId == t.Id);
                return new
                {
                    name = t.Name, kind = ProspectTraitRules.KindName(t.Kind), options = t.Kind == TraitKind.Choice ? t.Options : null,
                    forWhom = t.GroupId is null ? "all businesses" : "the group", why = card?.Why, howToCheck = card?.HowToCheck,
                    weight = t.Weight > 0 ? t.Weight : (int?)null,
                    notChecked = rows.Count(r => r.Missing.Contains(t.Name)),
                };
            }),
            businesses = rows.Take(limit).Select(r => new
            {
                id = r.P.Id, name = r.P.Name, city = r.P.City, address = r.P.Address, stage = r.P.Status.ToString(),
                website = r.P.Website, social = r.P.SocialUrl, phone = r.P.Phone,
                googleMaps = r.P.PlaceId is null ? null : $"https://www.google.com/maps/place/?q=place_id:{r.P.PlaceId}",
                rating = r.P.Rating, reviews = r.P.ReviewCount,
                notChecked = r.Missing, @checked = r.Total - r.Missing.Count, total = r.Total,
            }),
            note = rows.Count == 0
                ? "Everything is checked."
                : "Check what you can actually see, then set_characteristics with source. Not found is not \"no\": leave unknown ones not checked and note where you looked; the owner can settle them.",
        };
    }

    // ── points ────────────────────────────────────────────────────

    private static JsonObject PointsForSchema() => new()
    {
        ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" },
        ["description"] = "With weight: the answers that give the points, usually the missing thing: [\"no\"] for yes_no, or some of the options.",
    };

    private static (int Weight, List<string>? PointsFor) PointsArg(JsonObject a)
    {
        var weight = IntArg(a, "weight") ?? 0;
        List<string>? answers = a["pointsFor"] switch
        {
            null => null,
            JsonArray arr => arr.Select(x => x is JsonValue v && v.TryGetValue<string>(out var s) ? s : throw new ToolProblem("pointsFor must be texts.")).ToList(),
            _ => throw new ToolProblem("pointsFor must be a list of answers."),
        };
        if (weight == 0 && answers is { Count: > 0 }) throw new ToolProblem("pointsFor needs weight: how many points these answers give.");
        return (weight, answers);
    }

    /// <summary>The points of a business as the tools show them; null when no characteristic gives any.</summary>
    private static object? PointsOf(PointsResult? r) => r is null ? null : new
    {
        need = r.Need, earned = r.Earned, possible = r.Possible, @checked = r.Checked, total = r.Total, reasons = r.Reasons,
        note = r.Checked < r.Total ? "Not everything is checked: a low need may only mean it is not known yet." : null,
    };

    // ── helpers ───────────────────────────────────────────────────

    private async Task<ProspectGroup> GroupNamed(string name, CancellationToken ct)
    {
        var groups = await db.ProspectGroups.AsNoTracking().ToListAsync(ct);
        return groups.FirstOrDefault(g => string.Equals(g.Name, name.Trim(), StringComparison.OrdinalIgnoreCase))
               ?? throw new ToolProblem($"No group \"{name}\". Groups: {string.Join(", ", groups.Select(g => g.Name))}.");
    }

    /// <summary>The characteristics of a business as get_business shows them.</summary>
    private async Task<object> TraitsOf(Prospect p, CancellationToken ct) =>
        (await ProspectTraitRules.ForBusinessAsync(db, p.Id, p.GroupId, ct)).Select(t => new
        {
            name = t.Name, kind = t.Kind, value = t.Value ?? ProspectTraitRules.NotChecked,
            options = t.Kind == "choice" ? t.Options : null, scope = t.Scope, checkedAt = t.UpdatedAt, by = t.UpdatedBy,
            weight = t.Weight > 0 ? t.Weight : (int?)null, points = t.Points,
            confirmedByUser = t.Value is null ? (bool?)null : !t.ByAssistant, source = t.Source,
        }).ToList();
}
