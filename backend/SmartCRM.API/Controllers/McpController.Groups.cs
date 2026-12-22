using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using SmartCRM.Core.Entities;

namespace SmartCRM.API.Controllers;

/// <summary>
/// The MCP tools for groups of businesses (niches): read them with their offers, and add a new one before businesses
/// go into it. Groups are shared by everyone in the CRM; archiving and deleting stay in the site.
/// </summary>
public partial class McpController
{
    private static IEnumerable<JsonObject> GroupTools() =>
    [
        Tool("list_groups", "List groups",
            "The groups (niches) businesses belong to, with their exact names, offers in Hebrew, Russian and English, " +
            "how much such businesses can usually pay (typicalValue 0–100) and how many businesses each holds. " +
            "Read it before adding businesses: add_business takes a group by its exact name.",
            readOnly: true,
            ("includeInactive", Bool("Also archived groups (default false)."), false)),
        Tool("add_group", "Add a group",
            "Adds a group (niche) of businesses, e.g. \"Barbers\". Drafted first messages use the group's offer, so give it in all three languages. " +
            "If a group with that name exists (case ignored), nothing is added and the existing one comes back with alreadyExists: true; " +
            "its offers are not changed. Groups are shared by everyone in the CRM. Needs a key that may add businesses.",
            readOnly: false,
            ("name", Text($"The group's name, up to {ProspectGroupsController.MaxName} characters."), true),
            ("needsBooking", Bool("Such businesses book appointments, so a site without online booking is worth mentioning (default false)."), false),
            ("typicalValue", Number("How much such businesses can usually pay for software, 0–100 (a clinic 80, a kiosk 20)."), false),
            ("offerHe", Text($"What to offer them, one sentence in Hebrew, up to {ProspectGroupsController.MaxOffer} characters."), false),
            ("offerRu", Text($"The same in Russian, up to {ProspectGroupsController.MaxOffer} characters."), false),
            ("offerEn", Text($"The same in English, up to {ProspectGroupsController.MaxOffer} characters."), false),
            ("idempotencyKey", Text("Any unique string: calling again with the same key returns the first answer."), false)),
    ];

    private async Task<object> ListGroups(JsonObject a, CancellationToken ct)
    {
        var query = db.ProspectGroups.AsNoTracking();
        if (BoolArg(a, "includeInactive") != true) query = query.Where(g => g.IsActive);
        var groups = await query.OrderByDescending(g => g.IsActive).ThenBy(g => g.SortOrder).ThenBy(g => g.Name)
            .Select(g => new
            {
                id = g.Id, name = g.Name, isActive = g.IsActive, needsBooking = g.NeedsBooking, typicalValue = g.TypicalValue,
                prospectCount = g.Prospects.Count, offerHe = g.OfferHe, offerRu = g.OfferRu, offerEn = g.OfferEn,
            })
            .ToListAsync(ct);
        return new { count = groups.Count, groups };
    }

    private async Task<object> AddGroup(Caller c, JsonObject a, CancellationToken ct)
    {
        Require(c.Businesses, "add or change businesses");
        RequireEditor(c, "add groups");
        var request = new SaveProspectGroupRequest(
            Str(a, "name") ?? "", IsActive: true, NeedsBooking: BoolArg(a, "needsBooking") ?? false,
            Str(a, "offerHe"), Str(a, "offerRu"), Str(a, "offerEn"), SortOrder: null, TypicalValue: IntArg(a, "typicalValue"));
        if (ProspectGroupsController.CheckFields(request) is { } error) throw new ToolProblem(error);
        var idem = Str(a, "idempotencyKey");
        if (idem is { Length: > 100 }) throw new ToolProblem("idempotencyKey can be up to 100 characters.");
        if ((await IdempotentAnswers(c, "add_group", [idem], ct)).TryGetValue(idem ?? "", out var earlier)) return earlier;

        await using var tx = await ProspectGroupsController.LockGroupsAsync(db, ct);
        if (await ProspectGroupsController.SameNameAsync(db, request.Name, null, ct) is { } existing)
        {
            var offersGiven = request.OfferHe is not null || request.OfferRu is not null || request.OfferEn is not null;
            return new
            {
                id = existing.Id, name = existing.Name, isActive = existing.IsActive, alreadyExists = true, created = false,
                note = !existing.IsActive
                    ? "This group is archived, so add_business will not take it. Ask the user to bring it back in Smart CRM → Prospects → Groups."
                    : offersGiven || a.ContainsKey("needsBooking") || a.ContainsKey("typicalValue")
                        ? "The group already existed: its offers and settings were left as they were (list_groups shows them)."
                        : null,
            };
        }
        await CheckDailyLimit(c, 1, ct);

        var g = new ProspectGroup { SortOrder = await ProspectGroupsController.NextSortOrderAsync(db, ct) };
        ProspectGroupsController.Apply(g, request);
        db.ProspectGroups.Add(g);
        var answer = new JsonObject
        {
            ["id"] = g.Id.ToString(), ["name"] = g.Name, ["isActive"] = true, ["alreadyExists"] = false, ["created"] = true,
        };
        Audit(c, "add_group", "group", g.Id, g.Name, "added", idem, answer);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return answer;
    }
}
