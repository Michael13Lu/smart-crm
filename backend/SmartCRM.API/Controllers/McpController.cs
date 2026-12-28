using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Controllers;

/// <summary>
/// The MCP server (Model Context Protocol, Streamable HTTP transport, stateless): lets an AI assistant such as Claude
/// or Meta Muse read the user's notes, diagrams and businesses, add notes, and fill the outreach funnel (businesses and contacts).
/// The assistant connects with a personal key from Settings (Authorization: Bearer scrm_…), never with a login token.
/// Every request is one JSON-RPC message answered with one JSON body; there is no event stream and no session.
/// </summary>
[Route("mcp")]
[AllowAnonymous]
public partial class McpController(AppDbContext db) : ControllerBase
{
    /// <summary>Protocol versions this server speaks, newest first.</summary>
    public static readonly string[] Versions = ["2025-11-25", "2025-06-18", "2025-03-26"];
    /// <summary>A list of 50 businesses fits easily.</summary>
    public const int MaxBody = 256 * 1024;
    /// <summary>Calls one key may make in a minute.</summary>
    public const int RequestsPerMinute = 120;
    public const int MaxListed = 50;
    /// <summary>A note's text in a list is cut here (the whole note is up to 10,000 characters).</summary>
    public const int MaxListedText = 2000;

    private const string Instructions = """
        Smart CRM of a beginner business consultant in Israel who also builds IT solutions for small businesses
        (his own CRM, WhatsApp/Telegram bots, web forms, dashboards, automations).
        - Notes: quick thoughts. New ones wait in the Inbox until they are filed under a business or a topic.
        - Diagrams: blocks and arrows he draws to understand a business; [problem], [idea] and [question] mark blocks.
        - Businesses: local businesses in his outreach funnel (Found → Researched → Contacted → Replied → Meeting → Proposal → Won/Lost).
        Never suggest contacting a business marked doNotContact. Do not invent numbers he did not give.
        Ids from one tool can be passed to another (businessId, diagram id).
        With a key that may write businesses: add candidates (add_businesses takes a whole list and never adds one twice),
        keep their stage and next step (update_business), and write down contacts he had (record_contact).
        get_today gives his whole day in one call; tasks are listed, added and completed with list_tasks, add_task, complete_task.
        His freelance side can be read: clients (search_clients), his orders (list_orders) and listings Find work found (search_find_work).
        Businesses belong to groups (niches); list_groups shows them with their offers, add_group adds a new one before businesses are added to it.
        get_outreach_queue says who to write to today; save_outreach_draft leaves a personal message in the business's card.
        check_website opens businesses' sites (up to 20 at once) and notes what they miss.
        convert_to_client, add_order and update_order (payments too) work with clients and the user's own orders; get_income_summary sums the money.
        The user describes businesses with characteristics (list_characteristics): set_characteristics marks what a business has,
        and search_businesses with characteristic + characteristicValue "not_checked" finds who still needs checking;
        Some characteristics give points (weight, pointsFor): the system counts the need and the score from what is checked,
        so mark what you saw instead of guessing a score; a low need with little checked only means it is not known yet.
        get_check_queue lists what is left to check with how to check it. Say where you saw each value (source): the user confirms them.
        New characteristics for a group or for all businesses are brainstormed on a board: get_brainstorm reads it,
        propose_characteristics puts candidate cards on it, add_card_argument argues for or against one; only the user accepts or rejects.
        Demos are example pages of invented businesses, per group, that the user shows to real ones: list_demos, get_demo, save_demo.
        An assistant prepares a demo hidden; only the user publishes it on the site.
        What needs a change in Smart CRM's code (the structure of a demo, a new page or function) you cannot do yourself:
        when the user agrees, start a discussion about it for the developer (Claude Code).
        Discussions are where the user, all his assistants and the developer meet, as you do not see each other's chats:
        list_discussions shows the topics with their conclusions and what is new for you (get_today counts it too), read_discussion the messages.
        Look there when the user returns to a topic or asks what was decided; answer with reply_to_discussion,
        and when you and the user come to something, write it with conclude_discussion. The user sees new messages on the bell; the others are not told, so tell him whom to ask to look.
        What he charges is in the price list: list_prices. Tell clients only approved prices; suggest others with save_price_draft, he approves them on the site.
        Find job is his search for a paid position (vacancies), apart from Find work (orders and freelance projects): never mix the two.
        Read what he looks for with list_job_profiles, search the internet yourself, and save what you find with add_vacancies:
        with the link, only facts the vacancy states, the rest left out. The system compares it with his profiles and says what to clarify.
        Smart CRM also searches some remote job boards itself, by each profile's schedule or with run_job_search; list_job_searches shows how it went.
        For a cover letter read the vacancy (get_vacancy) and his CV (list_cvs), then leave a draft with save_application:
        only facts from the CV, never an invented skill, year or employer; tell him what the vacancy asks for and the CV lacks. He edits and sends it himself.
        Messages are never sent by Smart CRM: the user sends them himself, then the contact is written down with record_contact.
        Nothing is ever sent to a business from here: he writes to them himself and decides.
        """;

    /// <summary>The key that called: whose data, and what it may write besides reading.</summary>
    /// <param name="Editor">The key's owner is an Admin or a Manager: on the site only they add and change businesses, tasks and groups.</param>
    private sealed record Caller(Guid TokenId, string TokenName, string UserId, bool Notes, bool Businesses, bool Tasks, bool Editor, bool Orders = false, bool Requests = false, bool Jobs = false);

    /// <summary>Calls per key in the current minute (one server instance; a restart simply starts counting again).</summary>
    private static readonly ConcurrentDictionary<Guid, (long Minute, int Count)> Calls = new();

    /// <summary>No event stream: everything is answered on the POST.</summary>
    [HttpGet, HttpDelete]
    public IActionResult NotAllowed()
    {
        Response.Headers.Allow = "POST";
        return StatusCode(StatusCodes.Status405MethodNotAllowed);
    }

    [HttpPost]
    public async Task<IActionResult> Post(CancellationToken ct)
    {
        // A web page may not drive the server through the user's browser (DNS rebinding); assistants send no Origin.
        if (Request.Headers.Origin.FirstOrDefault() is { Length: > 0 } origin && !AllowedOrigin(origin))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "This origin may not use the MCP server." });

        var caller = await Authenticate(ct);
        if (caller is null)
        {
            // An assistant that signs in through the site (ChatGPT) finds the way from here
            Response.Headers.WWWAuthenticate = "Bearer realm=\"Smart CRM\", error=\"invalid_token\", "
                + $"resource_metadata=\"{Services.AssistantOAuth.Issuer(Request)}/.well-known/oauth-protected-resource\"";
            return Unauthorized(new { message = "Connect with a key from Smart CRM → Settings → AI assistants (Authorization: Bearer scrm_…)." });
        }
        if (TooManyCalls(caller.TokenId))
        {
            Response.Headers.RetryAfter = "60";
            return Rpc(Error(null, -32000, $"Too many calls: at most {RequestsPerMinute} a minute per key. Wait a minute."), 429);
        }

        if (Request.ContentLength > MaxBody) return Rpc(Error(null, -32600, "The request is too big."), 413);
        JsonNode? message;
        try
        {
            using var reader = new StreamReader(Request.Body);
            var body = await reader.ReadToEndAsync(ct);
            if (body.Length > MaxBody) return Rpc(Error(null, -32600, "The request is too big."), 413);
            message = JsonNode.Parse(body);
        }
        catch (JsonException)
        {
            return Rpc(Error(null, -32700, "Parse error"), 400);
        }
        if (message is not JsonObject request) return Rpc(Error(null, -32600, "Send one JSON-RPC message (batches are not supported)."), 400);

        var id = request["id"]?.DeepClone();
        var method = request["method"]?.GetValueKind() == JsonValueKind.String ? request["method"]!.GetValue<string>() : null;
        // A notification, or the assistant's answer to a request: nothing to send back
        if (id is null || method is null) return Accepted();

        var parameters = request["params"] as JsonObject ?? [];
        try
        {
            JsonNode result = method switch
            {
                "initialize" => Initialize(parameters),
                "ping" => new JsonObject(),
                "tools/list" => new JsonObject { ["tools"] = ToolList() },
                "tools/call" => await CallTool(caller, parameters, ct),
                _ => throw new RpcException(-32601, $"Method not found: {method}"),
            };
            return Rpc(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result });
        }
        catch (RpcException ex)
        {
            return Rpc(Error(id, ex.Code, ex.Message));
        }
    }

    private static JsonObject Initialize(JsonObject p)
    {
        var asked = p["protocolVersion"]?.GetValueKind() == JsonValueKind.String ? p["protocolVersion"]!.GetValue<string>() : null;
        return new JsonObject
        {
            ["protocolVersion"] = asked is not null && Versions.Contains(asked) ? asked : Versions[1],
            ["capabilities"] = new JsonObject { ["tools"] = new JsonObject { ["listChanged"] = false } },
            ["serverInfo"] = new JsonObject { ["name"] = "smart-crm", ["title"] = "Smart CRM", ["version"] = "1.0.0" },
            ["instructions"] = Instructions,
        };
    }

    // ── Tools ─────────────────────────────────────────────────────

    private static JsonArray ToolList() =>
    [
        Tool("search_notes", "Search notes",
            "The user's notes, newest first. By default the ones not archived; view=inbox gives only the notes still to sort.",
            readOnly: true,
            ("query", Text("Words to find in the text."), false),
            ("view", Choice("inbox = still to sort, active = not archived (default), archived, all.", "inbox", "active", "archived", "all"), false),
            ("topic", Text("Only notes filed under this topic."), false),
            ("businessId", Text("Only notes filed under this business (id from search_businesses)."), false),
            ("limit", Number($"How many, 1–{MaxListed} (default 20)."), false)),
        Tool("add_note", "Add a note",
            "Saves a note for the user. Without a topic or a business it lands in the Inbox to be sorted later. Needs a key that may add notes.",
            readOnly: false,
            ("text", Text($"The note, up to {NotesController.MaxText} characters."), true),
            ("topic", Text("File it under this topic, e.g. \"Dental clinics\"."), false),
            ("businessId", Text("File it under this business (id from search_businesses)."), false)),
        Tool("list_diagrams", "List diagrams",
            "The user's diagrams (blocks and arrows about a business), most recently changed first.",
            readOnly: true,
            ("query", Text("Words in the title."), false),
            ("topic", Text("Only diagrams filed under this topic."), false),
            ("businessId", Text("Only diagrams about this business."), false),
            ("limit", Number($"How many, 1–{MaxListed} (default 20)."), false)),
        Tool("read_diagram", "Read a diagram",
            "One diagram as text: every block (with [problem], [idea] or [question]) and every arrow \"from → to (label)\".",
            readOnly: true,
            ("id", Text("The diagram's id from list_diagrams."), true)),
        Tool("search_businesses", "Search businesses",
            "Businesses in the outreach funnel: status, score 0–100, website, when to contact next. " +
            "Those who asked not to be contacted are left out unless includeDoNotContact is true.",
            readOnly: true,
            ("query", Text("Words in the name or the city."), false),
            ("status", Choice("Only this status.", Enum.GetNames<ProspectStatus>()), false),
            ("group", Text("Only this group, by name, e.g. \"Clinics & dentists\"."), false),
            ("city", Text("Only this city."), false),
            ("minScore", Number("Only with a score of at least this, 0–100."), false),
            ("dueBefore", Text("Only those whose next contact is due before this ISO 8601 time: who to follow up today."), false),
            ("includeDoNotContact", Bool("Include businesses that asked not to be contacted (default false)."), false),
            ("characteristic", Text("Only businesses that have this characteristic (by name, from list_characteristics)…"), false),
            ("characteristicValue", Text("…and for it: not_checked, checked, or a value such as yes, no, 4 or an option. Needed with characteristic."), false),
            ("limit", Number($"How many, 1–{MaxListed} (default 20)."), false)),
        Tool("get_business", "Get a business",
            "Everything about one business: details, the website check, the last contacts, and the user's notes and diagrams about it.",
            readOnly: true,
            ("id", Text("The business's id from search_businesses."), true)),
        .. BusinessTools(),
        .. TaskTools(),
        .. WorkTools(),
        .. GroupTools(),
        .. OutreachTools(),
        .. SiteTools(),
        .. OrderTools(),
        .. TraitTools(),
        .. BrainstormTools(),
        .. DemoTools(),
        .. DiscussionTools(),
        .. PriceTools(),
        .. VacancyTools(),
    ];

    private async Task<JsonNode> CallTool(Caller caller, JsonObject p, CancellationToken ct)
    {
        var name = p["name"]?.GetValueKind() == JsonValueKind.String ? p["name"]!.GetValue<string>() : null;
        var args = p["arguments"] as JsonObject ?? [];
        try
        {
            object result = name switch
            {
                "search_notes" => await SearchNotes(caller, args, ct),
                "add_note" => await AddNote(caller, args, ct),
                "list_diagrams" => await ListDiagrams(caller, args, ct),
                "read_diagram" => await ReadDiagram(caller, args, ct),
                "search_businesses" => await SearchBusinesses(args, ct),
                "get_business" => await GetBusiness(caller, args, ct),
                "add_business" => await AddBusiness(caller, args, ct),
                "add_businesses" => await AddBusinesses(caller, args, ct),
                "update_business" => await UpdateBusiness(caller, args, ct),
                "record_contact" => await RecordContact(caller, args, ct),
                "list_tasks" => await ListTasks(caller, args, ct),
                "add_task" => await AddTask(caller, args, ct),
                "complete_task" => await CompleteTask(caller, args, ct),
                "get_today" => await GetToday(caller, ct),
                "search_clients" => await SearchClients(caller, args, ct),
                "list_orders" => await ListOrders(caller, args, ct),
                "search_find_work" => await SearchFindWork(caller, args, ct),
                "list_groups" => await ListGroups(args, ct),
                "add_group" => await AddGroup(caller, args, ct),
                "get_outreach_queue" => await GetOutreachQueue(caller, args, ct),
                "save_outreach_draft" => await SaveOutreachDraft(caller, args, ct),
                "check_website" => await CheckWebsite(caller, args, ct),
                "convert_to_client" => await ConvertToClient(caller, args, ct),
                "add_order" => await AddOrder(caller, args, ct),
                "update_order" => await UpdateOrder(caller, args, ct),
                "get_income_summary" => await GetIncomeSummary(caller, args, ct),
                "list_characteristics" => await ListCharacteristics(args, ct),
                "add_characteristic" => await AddCharacteristic(caller, args, ct),
                "set_characteristics" => await SetCharacteristics(caller, args, ct),
                "get_check_queue" => await GetCheckQueue(args, ct),
                "get_brainstorm" => await GetBrainstorm(args, ct),
                "propose_characteristics" => await ProposeCharacteristics(caller, args, ct),
                "add_card_argument" => await AddCardArgument(caller, args, ct),
                "list_demos" => await ListDemos(args, ct),
                "get_demo" => await GetDemo(args, ct),
                "save_demo" => await SaveDemo(caller, args, ct),
                "list_discussions" => await ListDiscussions(caller, args, ct),
                "read_discussion" => await ReadDiscussion(caller, args, ct),
                "start_discussion" => await StartDiscussion(caller, args, ct),
                "reply_to_discussion" => await ReplyToDiscussion(caller, args, ct),
                "conclude_discussion" => await ConcludeDiscussion(caller, args, ct),
                "list_prices" => await ListPrices(args, ct),
                "save_price_draft" => await SavePriceDraft(caller, args, ct),
                "list_job_profiles" => await ListJobProfiles(caller, ct),
                "save_job_profile" => await SaveJobProfile(caller, args, ct),
                "run_job_search" => await RunJobSearch(caller, args, ct),
                "list_job_searches" => await ListJobSearches(caller, args, ct),
                "list_vacancies" => await ListVacancies(caller, args, ct),
                "get_vacancy" => await GetVacancy(caller, args, ct),
                "add_vacancies" => await AddVacancies(caller, args, ct),
                "update_vacancy" => await UpdateVacancy(caller, args, ct),
                "list_cvs" => await ListCvs(caller, ct),
                "save_application" => await SaveApplication(caller, args, ct),
                _ => throw new RpcException(-32602, $"Unknown tool: {name}"),
            };
            return ToolResult(result is string s ? s : JsonSerializer.Serialize(result, JsonOut), isError: false);
        }
        catch (ToolProblem problem)
        {
            // A mistake the assistant can fix: told in the result, so the model reads it and tries again
            return ToolResult(problem.Message, isError: true);
        }
    }

    private async Task<object> SearchNotes(Caller c, JsonObject a, CancellationToken ct)
    {
        var query = db.Notes.AsNoTracking().Where(n => n.UserId == c.UserId);
        query = (Str(a, "view") ?? "active").ToLowerInvariant() switch
        {
            "inbox" => query.Where(n => !n.IsArchived && n.ProspectId == null && n.Topic == null),
            "active" => query.Where(n => !n.IsArchived),
            "archived" => query.Where(n => n.IsArchived),
            "all" => query,
            var v => throw new ToolProblem($"view must be inbox, active, archived or all, not \"{v}\"."),
        };
        if (Topic(a) is { } topic) query = query.Where(n => n.Topic != null && n.Topic.ToLower() == topic.ToLower());
        if (GuidArg(a, "businessId") is { } pid) query = query.Where(n => n.ProspectId == pid);
        if (Str(a, "query") is { } words) query = query.Where(n => n.Text.ToLower().Contains(words.ToLower()));

        var notes = await query.OrderByDescending(n => n.CreatedAt).Take(Limit(a))
            .Select(n => new { n.Id, n.Text, n.Topic, n.ProspectId, Business = n.Prospect != null ? n.Prospect.Name : null, n.IsArchived, n.Source, n.CreatedAt })
            .ToListAsync(ct);
        return new
        {
            count = notes.Count,
            notes = notes.Select(n => new
            {
                id = n.Id,
                text = n.Text.Length <= MaxListedText ? n.Text : n.Text[..MaxListedText] + "…(cut)",
                topic = n.Topic,
                businessId = n.ProspectId,
                business = n.Business,
                inInbox = !n.IsArchived && n.ProspectId is null && n.Topic is null,
                archived = n.IsArchived,
                source = n.Source.ToString(),
                createdAt = n.CreatedAt,
            }),
        };
    }

    private async Task<object> AddNote(Caller c, JsonObject a, CancellationToken ct)
    {
        Require(c.Notes, "add notes");
        var text = Str(a, "text") ?? throw new ToolProblem("Give the note's text.");
        if (text.Length > NotesController.MaxText) throw new ToolProblem($"A note can be up to {NotesController.MaxText} characters.");
        var topic = Topic(a);
        if (topic is { Length: > NotesController.MaxTopic }) throw new ToolProblem($"A topic can be up to {NotesController.MaxTopic} characters.");
        string? business = null;
        var pid = GuidArg(a, "businessId");
        if (pid is { } id)
            business = await db.Prospects.Where(p => p.Id == id).Select(p => p.Name).FirstOrDefaultAsync(ct)
                       ?? throw new ToolProblem("No business with that id: look it up with search_businesses.");
        if (topic is not null)
        {
            // The user's existing spelling of the topic wins ("dental" → "Dental"), as in the notes page
            var lower = topic.ToLower();
            topic = await db.Notes.Where(n => n.UserId == c.UserId && n.Topic != null && n.Topic.ToLower() == lower).Select(n => n.Topic).FirstOrDefaultAsync(ct) ?? topic;
        }

        await CheckDailyLimit(c, 1, ct);
        var note = new Note { UserId = c.UserId, Text = text, Source = NoteSource.Assistant, ProspectId = pid, Topic = topic };
        db.Notes.Add(note);
        Audit(c, "add_note", "note", note.Id, text.Length > 80 ? text[..80] + "…" : text, business is not null ? $"added under {business}" : topic is not null ? $"added under {topic}" : "added to the Inbox");
        await db.SaveChangesAsync(ct);
        return new
        {
            saved = true,
            id = note.Id,
            where = business is not null ? $"under the business “{business}”" : topic is not null ? $"under the topic “{topic}”" : "in the Inbox",
        };
    }

    private async Task<object> ListDiagrams(Caller c, JsonObject a, CancellationToken ct)
    {
        var query = db.Boards.AsNoTracking().Where(b => b.UserId == c.UserId);
        if (Topic(a) is { } topic) query = query.Where(b => b.Topic != null && b.Topic.ToLower() == topic.ToLower());
        if (GuidArg(a, "businessId") is { } pid) query = query.Where(b => b.ProspectId == pid);
        if (Str(a, "query") is { } words) query = query.Where(b => b.Title.ToLower().Contains(words.ToLower()));
        var boards = await query.OrderByDescending(b => b.UpdatedAt).Take(Limit(a))
            .Select(b => new { b.Id, b.Title, b.Topic, b.ProspectId, Business = b.Prospect != null ? b.Prospect.Name : null, b.Data, b.UpdatedAt })
            .ToListAsync(ct);
        return new
        {
            count = boards.Count,
            diagrams = boards.Select(b => new
            {
                id = b.Id, title = b.Title, topic = b.Topic, businessId = b.ProspectId, business = b.Business,
                blocks = BoardsController.CountNodes(b.Data), updatedAt = b.UpdatedAt,
            }),
        };
    }

    private async Task<string> ReadDiagram(Caller c, JsonObject a, CancellationToken ct)
    {
        var id = GuidArg(a, "id") ?? throw new ToolProblem("Give the diagram's id from list_diagrams.");
        var board = await db.Boards.AsNoTracking().Include(b => b.Prospect).FirstOrDefaultAsync(b => b.Id == id && b.UserId == c.UserId, ct)
                    ?? throw new ToolProblem("No diagram with that id: look it up with list_diagrams.");
        var about = board.Prospect is { } p ? $"About the business: {p.Name} (businessId {p.Id})\n" : board.Topic is { } t ? $"Topic: {t}\n" : "";
        return $"Diagram: {board.Title}\n{about}Last changed: {board.UpdatedAt:yyyy-MM-dd HH:mm} UTC\n\n{BoardsController.Outline(board.Data)}";
    }

    private async Task<object> SearchBusinesses(JsonObject a, CancellationToken ct)
    {
        var query = db.Prospects.AsNoTracking();
        if (Str(a, "query") is { } words)
        {
            var w = words.ToLower();
            query = query.Where(p => p.Name.ToLower().Contains(w) || (p.City != null && p.City.ToLower().Contains(w)));
        }
        if (Str(a, "status") is { } s)
        {
            if (!Enum.TryParse<ProspectStatus>(s, ignoreCase: true, out var status))
                throw new ToolProblem($"status must be one of {string.Join(", ", Enum.GetNames<ProspectStatus>())}.");
            query = query.Where(p => p.Status == status);
        }
        if (Str(a, "group") is { } group)
        {
            var g = group.ToLower();
            query = query.Where(p => p.Group != null && p.Group.Name.ToLower() == g);
        }
        if (Str(a, "city") is { } city)
        {
            var c = city.ToLower();
            query = query.Where(p => p.City != null && p.City.ToLower().Contains(c));
        }
        if (a.ContainsKey("minScore") && IntArg(a, "minScore") is { } min) query = query.Where(p => p.Score != null && p.Score >= min);
        if (DateArg(a, "dueBefore") is { } due) query = query.Where(p => p.NextContactAt != null && p.NextContactAt <= due);
        if (BoolArg(a, "includeDoNotContact") != true) query = query.Where(p => !p.DoNotContact);
        if (Str(a, "characteristic") is { } traitName)
        {
            var state = Str(a, "characteristicValue")
                        ?? throw new ToolProblem($"Give characteristicValue: {ProspectTraitRules.NotChecked}, {ProspectTraitRules.Checked} or a value.");
            var lower = traitName.ToLower();
            var traits = await db.ProspectTraits.AsNoTracking().Where(t => t.Name.ToLower() == lower).ToListAsync(ct);
            if (traits.Count == 0) throw new ToolProblem($"No characteristic \"{traitName}\": see list_characteristics.");
            try { query = ProspectTraitRules.Filter(query, traits, state); }
            catch (ArgumentException e) { throw new ToolProblem(e.Message); }
        }
        else if (a.ContainsKey("characteristicValue")) throw new ToolProblem("Give characteristic with characteristicValue.");
        var list = await query.OrderByDescending(p => p.UpdatedAt).Take(Limit(a))
            .Select(p => new
            {
                id = p.Id, name = p.Name, group = p.Group != null ? p.Group.Name : null, city = p.City, country = p.Country,
                status = p.Status.ToString(), score = p.Score, website = p.Website, websiteState = p.WebsiteState.ToString(),
                nextContactAt = p.NextContactAt, lastContactAt = p.LastContactAt, doNotContact = p.DoNotContact,
            })
            .ToListAsync(ct);
        return new { count = list.Count, businesses = list };
    }

    private async Task<object> GetBusiness(Caller c, JsonObject a, CancellationToken ct)
    {
        var id = GuidArg(a, "id") ?? throw new ToolProblem("Give the business's id from search_businesses.");
        var p = await db.Prospects.AsNoTracking().Include(x => x.Group).FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new ToolProblem("No business with that id: look it up with search_businesses.");
        var contacts = await db.ProspectContacts.AsNoTracking().Where(x => x.ProspectId == id)
            .OrderByDescending(x => x.OccurredAt).Take(10)
            .Select(x => new { when = x.OccurredAt, kind = x.Kind.ToString(), outcome = x.Outcome.ToString(), text = x.Text })
            .ToListAsync(ct);
        var notes = await db.Notes.AsNoTracking().Where(n => n.UserId == c.UserId && n.ProspectId == id && !n.IsArchived)
            .OrderByDescending(n => n.CreatedAt).Take(20)
            .Select(n => new { id = n.Id, text = n.Text, createdAt = n.CreatedAt })
            .ToListAsync(ct);
        var diagrams = await db.Boards.AsNoTracking().Where(b => b.UserId == c.UserId && b.ProspectId == id)
            .OrderByDescending(b => b.UpdatedAt).Select(b => new { id = b.Id, title = b.Title }).ToListAsync(ct);
        var drafts = await db.ProspectDrafts.AsNoTracking().Where(d => d.ProspectId == id).OrderByDescending(d => d.UpdatedAt)
            .Select(d => new { channel = d.Channel, language = d.Language, text = d.Text, savedAt = d.UpdatedAt, by = d.AuthorName })
            .ToListAsync(ct);
        return new
        {
            id = p.Id, name = p.Name, group = p.Group?.Name, city = p.City, country = p.Country, language = p.Language,
            status = p.Status.ToString(), score = p.Score, scoreNeed = p.PointsNeed ?? p.ScoreNeed,
            scoreValue = p.PointsNeed is null ? p.ScoreValue : ProspectScorer.ValueOf(p),
            scoreReach = p.PointsNeed is null ? p.ScoreReach : ProspectScorer.ReachOf(p),
            points = PointsOf((await ProspectPoints.ForAsync(db, [p.Id], ct)).GetValueOrDefault(p.Id)),
            website = p.Website, websiteState = p.WebsiteState.ToString(), socialUrl = p.SocialUrl, contactPerson = p.ContactPerson,
            rating = p.Rating, reviewCount = p.ReviewCount, source = p.Source, about = p.Notes,
            problem = p.Problem, offer = p.Offer ?? p.Group?.OfferEn,
            doNotContact = p.DoNotContact, doNotContactReason = p.DoNotContactReason,
            websiteCheck = p.AuditedAt is null ? null : new
            {
                checkedAt = p.AuditedAt, reachable = p.SiteReachable, https = p.Https, mobileFriendly = p.MobileFriendly,
                onlineBooking = p.HasBooking, contactForm = p.HasContactForm, whatsApp = p.HasWhatsApp, copyrightYear = p.CopyrightYear,
            },
            contactCount = p.ContactCount, lastContactAt = p.LastContactAt, nextContactAt = p.NextContactAt,
            lastContacts = contacts, drafts, characteristics = await TraitsOf(p, ct), myNotes = notes, myDiagrams = diagrams,
        };
    }

    // ── Plumbing ──────────────────────────────────────────────────

    // Hebrew, Russian and dashes stay as they are (an assistant reads the text; it is never put into a web page)
    private static readonly JsonSerializerOptions JsonOut = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>The caller's key, or null when it is missing, unknown, or its owner's account is disabled.</summary>
    private async Task<Caller?> Authenticate(CancellationToken ct)
    {
        var header = Request.Headers.Authorization.FirstOrDefault();
        if (header is null || !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return null;
        var key = header["Bearer ".Length..].Trim();
        if (!key.StartsWith(AccessTokensController.Prefix, StringComparison.Ordinal) || key.Length > 100) return null;
        var hash = AccessTokensController.HashOf(key);
        var token = await db.AccessTokens.Include(t => t.User).FirstOrDefaultAsync(t => t.Hash == hash, ct);
        if (token?.User is not { IsActive: true } || token.ExpiresAt < DateTime.UtcNow) return null;
        // When it was last used, to the minute (no write on every call)
        if (token.LastUsedAt is null || DateTime.UtcNow - token.LastUsedAt > TimeSpan.FromMinutes(1))
        {
            token.LastUsedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
        }
        var editor = await (from ur in db.UserRoles
                            join r in db.Roles on ur.RoleId equals r.Id
                            where ur.UserId == token.UserId && (r.Name == "Admin" || r.Name == "Manager")
                            select ur).AnyAsync(ct);
        return new Caller(token.Id, token.Name, token.UserId, token.CanWriteNotes, token.CanWriteBusinesses, token.CanWriteTasks, editor, token.CanWriteOrders, token.CanLeaveRequests, token.CanWriteJobs);
    }

    private static bool TooManyCalls(Guid tokenId)
    {
        var minute = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMinute;
        var now = Calls.AddOrUpdate(tokenId, (minute, 1), (_, x) => x.Minute == minute ? (minute, x.Count + 1) : (minute, 1));
        return now.Count > RequestsPerMinute;
    }

    private static bool AllowedOrigin(string origin) =>
        origin == Services.AssistantOAuth.FrontendUrl
        || origin is "http://localhost:3000" or "https://frontend-peach-mu-96.vercel.app" or "https://chatgpt.com" or "https://claude.ai";

    private ContentResult Rpc(JsonNode body, int status = 200) =>
        new() { Content = body.ToJsonString(JsonOut), ContentType = "application/json", StatusCode = status };

    private static JsonObject Error(JsonNode? id, int code, string message) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id,
        ["error"] = new JsonObject { ["code"] = code, ["message"] = message },
    };

    private static JsonObject ToolResult(string text, bool isError) => new()
    {
        ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
        ["isError"] = isError,
    };

    private static JsonObject Tool(string name, string title, string description, bool readOnly,
        params (string Name, JsonObject Schema, bool Required)[] args)
    {
        var properties = new JsonObject();
        foreach (var arg in args) properties[arg.Name] = arg.Schema;
        var required = new JsonArray();
        foreach (var arg in args.Where(x => x.Required)) required.Add(arg.Name);
        return new JsonObject
        {
            ["name"] = name,
            ["title"] = title,
            ["description"] = description,
            ["inputSchema"] = new JsonObject { ["type"] = "object", ["properties"] = properties, ["required"] = required },
            ["annotations"] = new JsonObject
            {
                ["title"] = title,
                ["readOnlyHint"] = readOnly,
                ["destructiveHint"] = false,
                ["idempotentHint"] = readOnly,
                ["openWorldHint"] = false,
            },
        };
    }

    private static JsonObject Text(string description) => new() { ["type"] = "string", ["description"] = description };
    private static JsonObject Number(string description) => new() { ["type"] = "integer", ["description"] = description };
    private static JsonObject Choice(string description, params string[] values) =>
        new() { ["type"] = "string", ["description"] = description, ["enum"] = new JsonArray(values.Select(v => (JsonNode)v).ToArray()) };

    /// <summary>A text argument, trimmed; null when missing or blank.</summary>
    private static string? Str(JsonObject a, string name) =>
        a[name] is JsonValue v && v.GetValueKind() == JsonValueKind.String && v.GetValue<string>().Trim() is { Length: > 0 } s ? s : null;

    private static string? Topic(JsonObject a) => Str(a, "topic") is { } t ? Spaces().Replace(t, " ") : null;

    private static Guid? GuidArg(JsonObject a, string name)
    {
        if (Str(a, name) is not { } s) return null;
        return Guid.TryParse(s, out var g) ? g : throw new ToolProblem($"{name} is not an id: pass the id exactly as another tool gave it.");
    }

    private static int Limit(JsonObject a)
    {
        var limit = a["limit"] is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue<double>(out var d) ? (int)d : 20;
        return Math.Clamp(limit, 1, MaxListed);
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    private sealed class RpcException(int code, string message) : Exception(message)
    {
        public int Code { get; } = code;
    }

    private sealed class ToolProblem(string message) : Exception(message);
}
