using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using SmartCRM.Core.Entities;

namespace SmartCRM.API.Controllers;

/// <summary>
/// The MCP tools that only read the freelance side: clients, the user's own orders and the listings found by Find work.
/// The user sees here what the site shows him: all clients, but only his own orders and his own listings.
/// </summary>
public partial class McpController
{
    /// <summary>How much of a long text (requirements, a listing's description) goes into a list.</summary>
    public const int MaxShortText = 500;

    private static readonly string[] OrderStages = ["found", "clarifying", "bid_sent", "agreed", "in_progress", "delivered", "paid", "lost"];
    private static readonly string[] ListingStatuses = ["new", "interesting", "applied", "skipped"];

    private static IEnumerable<JsonObject> WorkTools() =>
    [
        Tool("search_clients", "Search clients",
            "Clients (people and companies who ordered or may order work), by name, company, e-mail or phone, " +
            "each with the user's orders for them.",
            readOnly: true,
            ("query", Text("Words in the name, company, e-mail or phone."), false),
            ("status", Choice("Only clients with this status.", "new", "contacted", "qualified", "lost"), false),
            ("limit", Number($"How many, 1–{MaxListed} (default 20)."), false)),
        Tool("list_orders", "List orders",
            "The user's own orders: by default the active ones (not paid and not lost), the nearest deadline first. " +
            "Each has its stage, client, money, next step and dates.",
            readOnly: true,
            ("status", Choice("active (default), all, or one stage.", ["active", "all", .. OrderStages]), false),
            ("clientId", Text("Only orders of this client (id from search_clients)."), false),
            ("query", Text("Words in the title."), false),
            ("limit", Number($"How many, 1–{MaxListed} (default 20)."), false)),
        Tool("search_find_work", "Search found listings",
            "Project listings that Find work found on freelance platforms for the user, scored 0–100 by his settings. " +
            "Skipped ones are left out unless asked for. Nothing is sent to the platform.",
            readOnly: true,
            ("query", Text("Words in the title, description or skills."), false),
            ("status", Choice("Only listings with this status.", ListingStatuses), false),
            ("source", Text("Only from this platform, e.g. Freelancer.com."), false),
            ("minScore", Number("Only listings scored at least this, 0–100."), false),
            ("sort", Choice("found (newest found, default), posted, score or budget.", "found", "posted", "score", "budget"), false),
            ("limit", Number($"How many, 1–{MaxListed} (default 20)."), false)),
    ];

    private static string? Cut(string? text, int max = MaxShortText) =>
        text is null ? null : text.Length <= max ? text : text[..max] + "…(cut)";

    private static string Snake(string pascal) =>
        string.Concat(pascal.Select((ch, i) => char.IsUpper(ch) && i > 0 ? "_" + char.ToLowerInvariant(ch) : char.ToLowerInvariant(ch).ToString()));

    /// <summary>Words of a search, each escaped for ILIKE, so "50%" and "my_app" are searched as typed.</summary>
    private static List<string> LikeWords(string? text) =>
        (text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(10)
            .Select(w => "%" + w.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_") + "%").ToList();

    // ── search_clients ────────────────────────────────────────────

    private async Task<object> SearchClients(Caller c, JsonObject a, CancellationToken ct)
    {
        var query = db.Leads.AsNoTracking();
        if (OneOf(a, "status", "new", "contacted", "qualified", "lost") is { } s)
        {
            var leadStatus = Enum.Parse<LeadStatus>(s, true);
            query = query.Where(l => l.Status == leadStatus);
        }
        foreach (var w in LikeWords(Str(a, "query")))
            query = query.Where(l => EF.Functions.ILike(l.Name, w, @"\") || EF.Functions.ILike(l.Email, w, @"\")
                                     || (l.Company != null && EF.Functions.ILike(l.Company, w, @"\"))
                                     || (l.Phone != null && EF.Functions.ILike(l.Phone, w, @"\")));

        var clients = await query.OrderByDescending(l => l.UpdatedAt).Take(Limit(a))
            .Select(l => new
            {
                l.Id, l.Name, l.Company, l.Email, l.Phone, l.Status, l.Source, l.Notes, l.CreatedAt,
                Orders = l.Projects.Where(p => p.OwnerId == c.UserId).OrderByDescending(p => p.CreatedAt)
                    .Select(p => new { p.Id, p.Title, p.Status }).Take(10).ToList(),
            })
            .ToListAsync(ct);
        return new
        {
            count = clients.Count,
            clients = clients.Select(l => new
            {
                id = l.Id, name = l.Name, company = l.Company, email = l.Email, phone = l.Phone,
                status = l.Status.ToString().ToLowerInvariant(), source = l.Source, notes = Cut(l.Notes), createdAt = l.CreatedAt,
                orders = l.Orders.Select(o => new { id = o.Id, title = o.Title, status = Snake(o.Status.ToString()) }),
            }),
        };
    }

    // ── list_orders ───────────────────────────────────────────────

    private async Task<object> ListOrders(Caller c, JsonObject a, CancellationToken ct)
    {
        var query = db.Projects.AsNoTracking().Where(p => p.OwnerId == c.UserId);
        var status = OneOf(a, "status", ["active", "all", .. OrderStages]) ?? "active";
        if (status == "active") query = query.Where(p => p.Status != ProjectStatus.Paid && p.Status != ProjectStatus.Lost);
        else if (status != "all")
        {
            var stage = Enum.Parse<ProjectStatus>(status.Replace("_", ""), true);
            query = query.Where(p => p.Status == stage);
        }
        if (GuidArg(a, "clientId") is { } lead) query = query.Where(p => p.LeadId == lead);
        foreach (var w in LikeWords(Str(a, "query"))) query = query.Where(p => EF.Functions.ILike(p.Title, w, @"\"));

        // The nearest date that needs the user: an answer due, a follow-up, a delivery
        var orders = await query
            .OrderBy(p => (p.ResponseDeadline ?? p.NextContactAt ?? p.DueDate) == null)
            .ThenBy(p => p.ResponseDeadline ?? p.NextContactAt ?? p.DueDate)
            .ThenByDescending(p => p.UpdatedAt)
            .Take(Limit(a))
            .Select(p => new
            {
                p.Id, p.Title, p.Status, p.Platform, p.ProjectUrl, p.Requirements, p.NextAction, p.Technologies,
                p.Currency, p.ClientBudget, p.ClientBudgetMax, p.AgreedPrice, p.PaidAmount, p.PrepaymentStatus,
                p.ProgressPercent, p.ResponseDeadline, p.NextContactAt, p.DueDate, p.ExpectedPaymentAt, p.CreatedAt,
                Client = p.Lead == null ? null : new { p.Lead.Id, p.Lead.Name, p.Lead.Company },
                OpenQuestions = p.Questions.Count(q => q.Status == QuestionStatus.Open),
            })
            .ToListAsync(ct);
        return new
        {
            count = orders.Count,
            orders = orders.Select(o => new
            {
                id = o.Id, title = o.Title, status = Snake(o.Status.ToString()), platform = o.Platform, url = o.ProjectUrl,
                client = o.Client is null ? null : new { id = o.Client.Id, name = o.Client.Name, company = o.Client.Company },
                requirements = Cut(o.Requirements), nextAction = o.NextAction, technologies = o.Technologies,
                currency = o.Currency, clientBudget = o.ClientBudget, clientBudgetMax = o.ClientBudgetMax,
                agreedPrice = o.AgreedPrice, paid = o.PaidAmount, prepayment = Snake(o.PrepaymentStatus.ToString()),
                progressPercent = o.ProgressPercent, openQuestions = o.OpenQuestions,
                responseDeadline = o.ResponseDeadline, nextContactAt = o.NextContactAt, dueDate = o.DueDate,
                expectedPaymentAt = o.ExpectedPaymentAt, createdAt = o.CreatedAt,
            }),
        };
    }

    // ── search_find_work ──────────────────────────────────────────

    private async Task<object> SearchFindWork(Caller c, JsonObject a, CancellationToken ct)
    {
        var query = db.JobLeads.AsNoTracking().Where(l => l.UserId == c.UserId);
        if (OneOf(a, "status", ListingStatuses) is { } s)
        {
            var listingStatus = Enum.Parse<JobLeadStatus>(s, true);
            query = query.Where(l => l.Status == listingStatus);
        }
        else query = query.Where(l => l.Status != JobLeadStatus.Skipped);
        if (Str(a, "source") is { } source) query = query.Where(l => l.Source == source);
        if (IntArg(a, "minScore") is { } min) query = query.Where(l => l.Score >= Math.Clamp(min, 0, 100));
        foreach (var w in LikeWords(Str(a, "query")))
            query = query.Where(l => EF.Functions.ILike(l.Title, w, @"\")
                                     || (l.Description != null && EF.Functions.ILike(l.Description, w, @"\"))
                                     || (l.Skills != null && EF.Functions.ILike(l.Skills, w, @"\")));
        query = (OneOf(a, "sort", "found", "posted", "score", "budget") ?? "found") switch
        {
            "posted" => query.OrderByDescending(l => l.PostedAt),
            "score" => query.OrderByDescending(l => l.Score).ThenByDescending(l => l.PostedAt),
            // $25/h and $1,500 fixed are not comparable: fixed first, then monthly, then hourly, no budget last
            "budget" => query.OrderBy(l => l.BudgetUsd == null)
                .ThenBy(l => l.BudgetType == "fixed" ? 0 : l.BudgetType == "monthly" ? 1 : 2)
                .ThenByDescending(l => l.BudgetUsd).ThenByDescending(l => l.PostedAt),
            _ => query.OrderByDescending(l => l.FoundAt).ThenByDescending(l => l.Score),
        };

        var listings = await query.Take(Limit(a))
            .Select(l => new
            {
                l.Id, l.Title, l.Source, l.Url, l.Description, l.Skills, l.BudgetType, l.BudgetMin, l.BudgetMax, l.Currency,
                l.BudgetUsd, l.BidCount, l.AverageBid, l.PostedAt, l.FoundAt, l.Score, l.ScoreReasons, l.Status,
                l.ListingState, l.ProjectId,
            })
            .ToListAsync(ct);
        return new
        {
            count = listings.Count,
            listings = listings.Select(l => new
            {
                id = l.Id, title = l.Title, source = l.Source, url = l.Url, description = Cut(l.Description), skills = l.Skills,
                budget = new { type = l.BudgetType, min = l.BudgetMin, max = l.BudgetMax, currency = l.Currency, usd = l.BudgetUsd },
                bids = l.BidCount, averageBid = l.AverageBid, postedAt = l.PostedAt, foundAt = l.FoundAt,
                score = l.Score, scoreReasons = l.ScoreReasons, status = l.Status.ToString().ToLowerInvariant(),
                onPlatform = l.ListingState?.ToString().ToLowerInvariant(), orderId = l.ProjectId,
            }),
        };
    }
}
