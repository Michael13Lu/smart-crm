using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using SmartCRM.Core.Entities;

namespace SmartCRM.API.Controllers;

/// <summary>
/// The MCP tools for demos (example pages per group of businesses): read them, prepare a new one, change a hidden one.
/// Publishing, hiding and deleting stay on the site: what strangers can open is the user's decision.
/// </summary>
public partial class McpController
{
    private static JsonObject Rows(string description, int max, JsonObject item) =>
        new() { ["type"] = "array", ["maxItems"] = max, ["description"] = description, ["items"] = item };

    private static JsonObject Row(string[] required, params (string Name, JsonObject Schema)[] fields)
    {
        var properties = new JsonObject();
        foreach (var f in fields) properties[f.Name] = f.Schema;
        return new JsonObject { ["type"] = "object", ["properties"] = properties, ["required"] = new JsonArray(required.Select(r => (JsonNode)r).ToArray()) };
    }

    private static IEnumerable<JsonObject> DemoTools() =>
    [
        Tool("list_demos", "List demos",
            "The user's demos: example pages of invented businesses that he shows to real ones, with their group, public link and whether they are published.",
            readOnly: true,
            ("group", Text("Only demos of this group, by name, and those that fit any business."), false)),
        Tool("get_demo", "Get a demo",
            "One demo with everything its page says: texts, services, posts and steps.",
            readOnly: true,
            ("id", Text("The demo's id from list_demos."), true)),
        Tool("save_demo", "Save a demo",
            "Prepares a demo page, or changes one (id). Only the fields you give change; a list you give replaces the whole list. " +
            "copyFrom starts a new demo from another one, e.g. for another group. A demo you make is hidden until the user looks at it and publishes it on the site; " +
            "a published one cannot be changed from here: make a copy. " +
            "Every page also has a ready form (name, phone, service, details) that turns a request into a WhatsApp message, so do not write one. " +
            "The business must be invented: no real business's name, phone or reviews, and never write a review as if a client said it. " +
            "Needs a key that may add businesses.",
            readOnly: false,
            ("id", Text("The demo to change. Without it a new one is made."), false),
            ("copyFrom", Text("For a new demo: the id of the demo to start from."), false),
            ("group", Text("The group it is for, by its exact name; \"any\" = fits any business."), false),
            ("title", Text($"The user's own name for it, up to {Demo.MaxTitle} characters. Needed for a new one."), false),
            ("slug", Text("The end of its public address: English letters, digits and hyphens, e.g. electrician. Made up when empty."), false),
            ("language", Choice("The page's language (Hebrew also sets right to left).", DemosController.Languages), false),
            ("accent", Choice("The main color.", DemosController.Accents), false),
            ("icon", Choice("The logo's icon.", DemosController.Icons), false),
            ("businessName", Text("The invented business's name. Needed for a new one."), false),
            ("headline", Text("The big line at the top, up to 300 characters. Needed for a new one."), false),
            ("about", Text("Two or three sentences under it, up to 1000 characters."), false),
            ("phone", Text("An obviously invented phone, e.g. 050-000-0000."), false),
            ("area", Text("Where it works, e.g. Holon and around."), false),
            ("services", Rows("What it does, up to 9.", 9, Row(["title"], ("title", Text("Up to 100 characters.")), ("text", Text("One sentence, up to 300 characters.")))), false),
            ("posts", Rows("Posts of its social feed, up to 12.", 12, Row(["text", "art"],
                ("label", Text("A short tag, e.g. Tip.")), ("text", Text("The post, up to 1000 characters.")),
                ("art", Choice("Its drawing.", DemosController.Arts)))), false),
            ("steps", Rows("How to order, up to 5 short steps.", 5, Text("One step.")), false)),
    ];

    private static object DemoHead(Demo d) => new
    {
        id = d.Id, title = d.Title, group = d.Group?.Name ?? "any", published = d.IsPublished,
        link = $"{Services.AssistantOAuth.FrontendUrl}/demo/{d.Slug}", slug = d.Slug, updatedAt = d.UpdatedAt,
    };

    private async Task<object> ListDemos(JsonObject a, CancellationToken ct)
    {
        var query = db.Demos.AsNoTracking().Include(d => d.Group).AsQueryable();
        if (Str(a, "group") is { } group)
        {
            var g = group.ToLower();
            query = query.Where(d => d.GroupId == null || d.Group!.Name.ToLower() == g);
        }
        var demos = await query.OrderBy(d => d.CreatedAt).ToListAsync(ct);
        return new { count = demos.Count, demos = demos.Select(DemoHead), note = "A link opens only while the demo is published." };
    }

    private async Task<Demo> DemoById(JsonObject a, string name, CancellationToken ct)
    {
        var id = GuidArg(a, name) ?? throw new ToolProblem("Give the demo's id from list_demos.");
        return await db.Demos.Include(d => d.Group).FirstOrDefaultAsync(d => d.Id == id, ct)
               ?? throw new ToolProblem("No demo with that id: look it up with list_demos.");
    }

    private async Task<object> GetDemo(JsonObject a, CancellationToken ct)
    {
        var d = await DemoById(a, "id", ct);
        return new { demo = DemoHead(d), content = DemosController.Parse(d.Content) };
    }

    private async Task<object> SaveDemo(Caller c, JsonObject a, CancellationToken ct)
    {
        Require(c.Businesses, "add or change demos");
        RequireEditor(c, "add or change demos");
        var changing = a["id"] is not null;
        if (changing && a["copyFrom"] is not null) throw new ToolProblem("Give id to change a demo, or copyFrom to start a new one, not both.");
        var demo = changing ? await DemoById(a, "id", ct) : new Demo();
        if (demo.IsPublished)
            throw new ToolProblem("This demo is published, clients may have its link, so it is changed only on the site. Make a copy with copyFrom, or ask the user to hide it first.");
        var from = changing ? demo : a["copyFrom"] is not null ? await DemoById(a, "copyFrom", ct) : null;
        var old = from is null ? new DemoContent("he", "blue", "star", null, null, null, null, null, null, null, null) : DemosController.Parse(from.Content);

        var groupId = from?.GroupId;
        if (Str(a, "group") is { } group)
            groupId = group.Equals("any", StringComparison.OrdinalIgnoreCase)
                ? null : GroupByName(await db.ProspectGroups.AsNoTracking().Where(g => g.IsActive).ToListAsync(ct), group);

        // A given field replaces the old one, also with an empty text
        string? T(string name, string? before) => a[name] switch
        {
            null => before,
            JsonValue v when v.GetValueKind() == JsonValueKind.String => v.GetValue<string>(),
            _ => throw new ToolProblem($"{name} must be text."),
        };
        List<X>? L<X>(string name, List<X>? before)
        {
            if (a[name] is null) return before;
            try { return a[name].Deserialize<List<X>>(JsonOut); }
            catch (JsonException) { throw new ToolProblem($"{name} must be a list in the shape the tool describes."); }
        }
        var content = new DemoContent(T("language", old.Language), T("accent", old.Accent), T("icon", old.Icon), T("businessName", old.BusinessName),
            T("headline", old.Headline), T("about", old.About), T("phone", old.Phone), T("area", old.Area),
            L("services", old.Services), L("posts", old.Posts), L("steps", old.Steps));

        await CheckDailyLimit(c, 1, ct);
        var title = T("title", changing ? demo.Title : null);
        if (DemosController.Apply(demo, new SaveDemoRequest(groupId, title, T("slug", null), IsPublished: false, content)) is { } error) throw new ToolProblem(error);
        if (!changing) db.Demos.Add(demo);
        Audit(c, "save_demo", "demo", demo.Id, demo.Title, changing ? "changed (hidden)" : "added (hidden)");
        if (await DemosController.TrySaveAsync(db, demo, ct) is { } problem) throw new ToolProblem(problem);
        return new
        {
            saved = true, id = demo.Id, slug = demo.Slug, published = false,
            note = "The demo is hidden. Ask the user to look at it and publish it in Smart CRM → Prospects → Demos; the link works after that.",
        };
    }
}
