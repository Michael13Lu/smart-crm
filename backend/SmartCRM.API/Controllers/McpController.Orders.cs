using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Mapping;
using SmartCRM.API.Services;
using SmartCRM.Core.Domain;
using SmartCRM.Core.DTOs.Projects;
using SmartCRM.Core.Entities;

namespace SmartCRM.API.Controllers;

/// <summary>
/// The MCP tools for clients and orders: convert_to_client, add_order, update_order (a payment goes through the same
/// rules as on the site) and get_income_summary. Writing needs a key with the "Clients &amp; orders" right; orders are
/// always the key owner's own.
/// </summary>
public partial class McpController
{
    private const int MaxRequirements = 4000;
    private static readonly string[] PaymentKinds = ["payment", "prepayment", "final"];

    private static JsonObject Money(string description) => new() { ["type"] = "number", ["description"] = description };

    /// <summary>The order fields add_order and update_order take, with their descriptions.</summary>
    private static (string, JsonObject, bool)[] OrderFields() =>
    [
        ("status", Choice("Stage of the order.", OrderStages), false),
        ("requirements", Text("What the client asks for."), false),
        ("nextAction", Text("The next step, in a few words."), false),
        ("platform", Text("Where it came from, e.g. Upwork or Direct."), false),
        ("url", Text("Link to the listing or the client's brief."), false),
        ("currency", Text("3-letter code (default ILS)."), false),
        ("agreedPrice", Money("The agreed price."), false),
        ("clientBudget", Money("The client's budget."), false),
        ("dueDate", Text("When the work is due, ISO 8601."), false),
        ("nextContactAt", Text("When to get back to the client, ISO 8601."), false),
        ("responseDeadline", Text("By when to answer the client, ISO 8601."), false),
        ("expectedPaymentAt", Text("When the money is expected, ISO 8601."), false),
    ];

    private static IEnumerable<JsonObject> OrderTools() =>
    [
        Tool("convert_to_client", "Make a client from a business",
            "Makes a client card from a business in the outreach funnel (once: the second time it returns the same client) " +
            "and links them, like the card's \"Make client\" button. markWon also moves the business to Won. " +
            "Then add_order can take the business or the client.",
            readOnly: false,
            ("businessId", Text("The business."), true),
            ("markWon", Bool("Also move the business to Won and stop its follow-ups (default false; needs the businesses right)."), false)),
        Tool("add_order", "Add an order",
            "Adds an order to the user's own orders. The client is clientId (from search_clients) or businessId " +
            "(a business already made a client). Stage defaults to found.",
            readOnly: false,
            [("title", Text("What the order is, in a few words."), true),
             ("clientId", Text("The client."), false),
             ("businessId", Text("Or the business that is a client."), false),
             .. OrderFields(),
             ("idempotencyKey", Text("Any unique string: calling again with the same key returns the first answer."), false)]),
        Tool("update_order", "Update an order",
            "Changes the user's own order: only the fields given change, null clears one. payment writes down money " +
            "received into the order's journal, like the site: a delivered order becomes paid when the payments reach the " +
            "agreed price or paymentKind is final. Use idempotencyKey with a payment, so a retry does not count it twice.",
            readOnly: false,
            [("orderId", Text("The order (id from list_orders)."), true),
             ("title", Text("New title."), false),
             ("clientId", Text("Move the order to this client; null unlinks it."), false),
             .. OrderFields(),
             ("progressPercent", Number("How far the work is, 0–100."), false),
             ("payment", Money("Money received now, in the order's currency."), false),
             ("paymentKind", Choice("payment (default), prepayment, or final (closes a delivered order even below the price).", PaymentKinds), false),
             ("paymentDate", Text("When it was received, ISO 8601 (default now)."), false),
             ("paymentNote", Text("A note for the payment, e.g. how it was paid."), false),
             ("idempotencyKey", Text("Any unique string: calling again with the same key returns the first answer."), false)]),
        Tool("get_income_summary", "Income summary",
            "Money received from the user's own orders per currency and month, what delivered orders still owe " +
            "(and how much is overdue) and the latest payments. The same numbers as the Reports page.",
            readOnly: true,
            ("months", Number("How many calendar months back, this one included, 1–36 (default 3)."), false)),
    ];

    // ── convert_to_client ─────────────────────────────────────────

    private async Task<object> ConvertToClient(Caller c, JsonObject a, CancellationToken ct)
    {
        Require(c.Orders, "add clients and orders");
        RequireEditor(c, "add clients");
        var id = GuidArg(a, "businessId") ?? throw new ToolProblem("Give businessId.");
        var markWon = BoolArg(a, "markWon") ?? false;
        if (markWon) Require(c.Businesses, "change businesses");

        await using var tx = await ProspectsController.LockProspectsAsync(db, ct);
        var p = await db.Prospects.Include(x => x.Group).FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new ToolProblem("No business with that id.");
        var lead = p.LeadId is { } leadId ? await db.Leads.FirstOrDefaultAsync(l => l.Id == leadId, ct) : null;
        var won = markWon && p.Status != ProspectStatus.Won;
        var created = lead is null;
        if (created || won) await CheckDailyLimit(c, 1, ct);
        if (won)
        {
            p.Status = ProspectStatus.Won;
            p.NextContactAt = null;
        }
        if (created)
        {
            lead = ProspectsController.NewClient(p, c.UserId);
            db.Leads.Add(lead);
            p.LeadId = lead.Id;
        }
        if (created || won)
        {
            p.UpdatedAt = DateTime.UtcNow;
            Audit(c, "convert_to_client", "business", p.Id, p.Name,
                string.Join("; ", new[] { created ? "made a client" : null, won ? "moved to Won" : null }.Where(x => x is not null)));
            await db.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct);
        return new
        {
            clientId = lead!.Id, client = lead.Name, company = lead.Company, created, businessId = p.Id, business = p.Name,
            businessStatus = p.Status.ToString(),
            note = created ? "Client made. add_order can take this clientId or the businessId." : "This business already was a client: nothing new was made.",
        };
    }

    // ── add_order ─────────────────────────────────────────────────

    private async Task<object> AddOrder(Caller c, JsonObject a, CancellationToken ct)
    {
        Require(c.Orders, "add clients and orders");
        RequireEditor(c, "add orders");
        var idem = Str(a, "idempotencyKey");
        if (idem is { Length: > 100 }) throw new ToolProblem("idempotencyKey can be up to 100 characters.");
        if ((await IdempotentAnswers(c, "add_order", [idem], ct)).TryGetValue(idem ?? "", out var earlier)) return earlier;

        var title = Str(a, "title") ?? throw new ToolProblem("Give the order a title.");
        var leadId = await ClientOf(a, ct);
        var stage = StageArg(a, "status") ?? ProjectStatus.Found;
        var request = new SaveProjectRequest(
            title, Str(a, "requirements"), null, Str(a, "nextAction"), stage, Str(a, "platform"), Str(a, "url"), null,
            Str(a, "currency"), null, DecimalArg(a, "clientBudget"), null, DecimalArg(a, "agreedPrice"), null, null, null,
            DateArg(a, "responseDeadline"), DateArg(a, "nextContactAt"), null, DateArg(a, "dueDate"), DateArg(a, "expectedPaymentAt"), leadId);
        CheckOrder(request);
        await CheckDailyLimit(c, 1, ct);

        var now = DateTime.UtcNow;
        var p = new Project { OwnerId = c.UserId, Status = stage };
        ProjectsController.Apply(p, request);
        ProjectWorkflow.ApplyStatus(p, p.Status, now);
        db.Projects.Add(p);
        var editor = new OrderEditor(db, c.UserId);
        editor.Log(p, LogEntryType.StatusChange, $"Card created — {ProjectMapper.StatusLabel(p.Status)}", $"By {Signature(c)}");
        editor.SyncReminders(p);
        var answer = JsonSerializer.SerializeToNode(await OrderView(p, ct), JsonOut)!;
        answer["created"] = true;
        Audit(c, "add_order", "order", p.Id, p.Title, "added", idem, answer);
        await db.SaveChangesAsync(ct);
        return answer;
    }

    // ── update_order ──────────────────────────────────────────────

    private async Task<object> UpdateOrder(Caller c, JsonObject a, CancellationToken ct)
    {
        Require(c.Orders, "add clients and orders");
        RequireEditor(c, "change orders");
        var idem = Str(a, "idempotencyKey");
        if (idem is { Length: > 100 }) throw new ToolProblem("idempotencyKey can be up to 100 characters.");
        if ((await IdempotentAnswers(c, "update_order", [idem], ct)).TryGetValue(idem ?? "", out var earlier)) return earlier;

        var id = GuidArg(a, "orderId") ?? throw new ToolProblem("Give orderId.");
        var p = await db.Projects.Include(x => x.Reminders).Include(x => x.Questions).Include(x => x.EstimateItems).AsSplitQuery()
                    .FirstOrDefaultAsync(x => x.Id == id && x.OwnerId == c.UserId, ct)
                ?? throw new ToolProblem("No order with that id among the user's orders.");
        string[] editable = ["title", "clientId", "status", "requirements", "nextAction", "platform", "url", "currency", "agreedPrice",
            "clientBudget", "dueDate", "nextContactAt", "responseDeadline", "expectedPaymentAt", "progressPercent", "payment"];
        if (!a.ContainsKey("payment") && (a.ContainsKey("paymentKind") || a.ContainsKey("paymentDate") || a.ContainsKey("paymentNote")))
            throw new ToolProblem("Give payment (the amount) with paymentKind, paymentDate or paymentNote.");
        if (!editable.Any(a.ContainsKey)) throw new ToolProblem($"Nothing to change: give one of {string.Join(", ", editable)}.");

        string? Field(string name, string? current) => a.ContainsKey(name) ? Str(a, name) : current;
        decimal? Amount(string name, decimal? current) => a.ContainsKey(name) ? DecimalArg(a, name) : current;
        DateTime? When(string name, DateTime? current) => a.ContainsKey(name) ? DateArg(a, name) : current;
        var stage = a.ContainsKey("status") ? StageArg(a, "status") ?? throw new ToolProblem("status cannot be cleared.") : (ProjectStatus?)null;
        var leadId = a.ContainsKey("clientId") ? await ClientOf(a, ct) : p.LeadId;
        var progress = a.ContainsKey("progressPercent") ? IntArg(a, "progressPercent") ?? throw new ToolProblem("progressPercent cannot be cleared.") : (int?)null;
        if (progress is < 0 or > 100) throw new ToolProblem("progressPercent must be 0–100.");

        decimal? payment = null;
        if (a.ContainsKey("payment"))
        {
            payment = DecimalArg(a, "payment") ?? throw new ToolProblem("payment must be a number.");
            if (payment <= 0) throw new ToolProblem("payment must be greater than zero.");
            if (payment > 1_000_000_000) throw new ToolProblem("payment is too large.");
        }
        var kind = OneOf(a, "paymentKind", PaymentKinds) ?? "payment";
        var paidAt = DateArg(a, "paymentDate") ?? DateTime.UtcNow;
        var paymentNote = Str(a, "paymentNote");
        if (paymentNote is { Length: > 1000 }) throw new ToolProblem("paymentNote can be up to 1000 characters.");
        if (paidAt > DateTime.UtcNow.AddDays(1)) throw new ToolProblem("paymentDate cannot be in the future: write a payment down when it comes.");

        var request = new SaveProjectRequest(
            Field("title", p.Title) ?? throw new ToolProblem("title cannot be cleared."), Field("requirements", p.Requirements), p.ExpectedResult,
            Field("nextAction", p.NextAction), null, Field("platform", p.Platform), Field("url", p.ProjectUrl), p.Technologies,
            Field("currency", p.Currency), p.HourlyRate, Amount("clientBudget", p.ClientBudget), p.ClientBudgetMax, Amount("agreedPrice", p.AgreedPrice),
            p.PrepaymentStatus, p.PrepaymentAmount, p.PlannedHours, When("responseDeadline", p.ResponseDeadline), When("nextContactAt", p.NextContactAt),
            p.StartDate, When("dueDate", p.DueDate), When("expectedPaymentAt", p.ExpectedPaymentAt), leadId);
        CheckOrder(request);
        await CheckDailyLimit(c, 1, ct);

        var before = OrderSnapshot(p);
        var editor = new OrderEditor(db, c.UserId);
        ProjectsController.Apply(p, request);
        if (stage is { } s) editor.ChangeStatus(p, s, details: $"By {Signature(c)}");
        if (progress is { } pct) p.ProgressPercent = pct;
        string? paymentLine = null;
        if (payment is { } money)
        {
            paymentLine = editor.AddPayment(p, money, paidAt, paymentNote is null ? $"By {Signature(c)}" : $"{paymentNote} — {Signature(c)}",
                isPrepayment: kind == "prepayment", isFinal: kind == "final");
        }
        p.UpdatedAt = DateTime.UtcNow;
        editor.SyncReminders(p);

        var changes = Changes(before, OrderSnapshot(p));
        var answer = JsonSerializer.SerializeToNode(await OrderView(p, ct), JsonOut)!;
        answer["changes"] = new JsonArray(changes.Select(x => (JsonNode)x).ToArray());
        answer["payment"] = paymentLine;
        Audit(c, "update_order", "order", p.Id, p.Title,
            changes.Count == 0 ? "nothing changed" : string.Join("; ", paymentLine is null ? changes : changes.Prepend(paymentLine)), idem, answer);
        await db.SaveChangesAsync(ct);
        return answer;
    }

    // ── get_income_summary ────────────────────────────────────────

    private async Task<object> GetIncomeSummary(Caller c, JsonObject a, CancellationToken ct)
    {
        var months = Math.Clamp(IntArg(a, "months") ?? 3, 1, 36);
        var r = await ReportsController.IncomeAsync(db, c.UserId, months);
        return new
        {
            from = r.FromMonth, to = r.ToMonth, note = "Months are calendar months, the same as on the Reports page.",
            currencies = r.Currencies.Select(cur =>
            {
                var rows = r.Months.Where(m => m.Currency == cur).ToList();
                var owed = r.Outstanding.FirstOrDefault(o => o.Currency == cur);
                return new
                {
                    currency = cur,
                    received = rows.Sum(m => m.Received), payments = rows.Sum(m => m.Payments),
                    hours = rows.Sum(m => m.Hours), ordersPaid = rows.Sum(m => m.OrdersPaid),
                    thisMonth = rows.LastOrDefault()?.Received ?? 0,
                    months = rows.Select(m => new { month = m.Month, received = m.Received, payments = m.Payments, hours = m.Hours, ordersPaid = m.OrdersPaid }),
                    awaitingPayment = owed?.AwaitingPayment ?? 0, awaitingOrders = owed?.AwaitingOrders ?? 0,
                    overdue = owed?.Overdue ?? 0, overdueOrders = owed?.OverdueOrders ?? 0,
                };
            }),
            latestPayments = r.Payments.Take(10).Select(x => new
            {
                date = x.Date, orderId = x.ProjectId, order = x.ProjectTitle, client = x.Client, currency = x.Currency, amount = x.Amount, summary = x.Summary,
            }),
        };
    }

    // ── helpers ───────────────────────────────────────────────────

    /// <summary>The client of an order: clientId, or businessId of a business already made a client.</summary>
    private async Task<Guid?> ClientOf(JsonObject a, CancellationToken ct)
    {
        Guid? fromClient = null, fromBusiness = null;
        if (GuidArg(a, "clientId") is { } clientId)
            fromClient = await db.Leads.AnyAsync(l => l.Id == clientId, ct) ? clientId : throw new ToolProblem("No client with that clientId.");
        if (GuidArg(a, "businessId") is { } businessId)
        {
            var business = await db.Prospects.AsNoTracking().Where(x => x.Id == businessId).Select(x => new { x.LeadId }).FirstOrDefaultAsync(ct)
                           ?? throw new ToolProblem("No business with that businessId.");
            fromBusiness = business.LeadId is { } lead && await db.Leads.AnyAsync(l => l.Id == lead, ct)
                ? lead : throw new ToolProblem("This business is not a client yet: call convert_to_client first.");
        }
        if (fromClient is not null && fromBusiness is not null && fromClient != fromBusiness)
            throw new ToolProblem("clientId and businessId point to different clients: give one.");
        return fromClient ?? fromBusiness;
    }

    private static void CheckOrder(SaveProjectRequest r)
    {
        if (ProjectsController.Validate(r) is { } error) throw new ToolProblem(error);
        if (r.Title.Trim().Length > 300) throw new ToolProblem("title can be up to 300 characters.");
        if (r.Requirements is { Length: > MaxRequirements }) throw new ToolProblem($"requirements can be up to {MaxRequirements} characters.");
        if (r.NextAction is { Length: > 500 }) throw new ToolProblem("nextAction can be up to 500 characters.");
        if (r.Platform is { Length: > 100 }) throw new ToolProblem("platform can be up to 100 characters.");
        if (r.ProjectUrl is { Length: > 1000 }) throw new ToolProblem("url can be up to 1000 characters.");
        if (r.AgreedPrice > 1_000_000_000 || r.ClientBudget > 1_000_000_000) throw new ToolProblem("The amount is too large.");
    }

    private async Task<object> OrderView(Project p, CancellationToken ct)
    {
        var client = p.LeadId is { } leadId
            ? await db.Leads.AsNoTracking().Where(l => l.Id == leadId).Select(l => new { id = l.Id, name = l.Name, company = l.Company }).FirstOrDefaultAsync(ct)
            : null;
        return new
        {
            id = p.Id, title = p.Title, status = Snake(p.Status.ToString()), client, currency = p.Currency,
            agreedPrice = p.AgreedPrice, paid = p.PaidAmount ?? 0, prepayment = Snake(p.PrepaymentStatus.ToString()),
            progressPercent = p.ProgressPercent, nextAction = p.NextAction, platform = p.Platform, url = p.ProjectUrl,
            dueDate = p.DueDate, nextContactAt = p.NextContactAt, responseDeadline = p.ResponseDeadline,
            expectedPaymentAt = p.ExpectedPaymentAt, paidAt = p.PaidAt,
        };
    }

    private static Dictionary<string, string> OrderSnapshot(Project p)
    {
        static string D(DateTime? d) => d?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "none";
        static string M(decimal? m) => m?.ToString("0.##", CultureInfo.InvariantCulture) ?? "none";
        return new()
        {
            ["title"] = p.Title, ["stage"] = Snake(p.Status.ToString()), ["client"] = p.LeadId?.ToString() ?? "none",
            ["requirements"] = p.Requirements is null ? "none" : "set", ["next step"] = p.NextAction ?? "none",
            ["platform"] = p.Platform ?? "none", ["url"] = p.ProjectUrl ?? "none", ["currency"] = p.Currency,
            ["agreed price"] = M(p.AgreedPrice), ["client budget"] = M(p.ClientBudget), ["paid"] = M(p.PaidAmount ?? 0),
            ["progress"] = $"{p.ProgressPercent}%", ["due"] = D(p.DueDate), ["next contact"] = D(p.NextContactAt),
            ["answer by"] = D(p.ResponseDeadline), ["payment expected"] = D(p.ExpectedPaymentAt),
        };
    }

    private static ProjectStatus? StageArg(JsonObject a, string name) =>
        OneOf(a, name, OrderStages) is { } s ? Enum.Parse<ProjectStatus>(s.Replace("_", ""), ignoreCase: true) : null;

    private static decimal? DecimalArg(JsonObject a, string name)
    {
        if (a[name] is null) return null;
        if (a[name] is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue<decimal>(out var d)) return Math.Round(d, 2);
        throw new ToolProblem($"{name} must be a number.");
    }
}
