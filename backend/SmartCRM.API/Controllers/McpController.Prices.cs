using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;

namespace SmartCRM.API.Controllers;

/// <summary>The MCP tools for the price list: assistants read it and prepare drafts; only the user approves a price, on the site.</summary>
public partial class McpController
{
    private static IEnumerable<JsonObject> PriceTools() =>
    [
        Tool("list_prices", "List prices",
            "The user's price list: what he sells, the hours of work, the usual price, the price for the first clients (it goes first while it is set), " +
            "monthly and hourly payments, extra costs and terms. approved = the user stands by it: only such prices may be told to a client. " +
            "The others are drafts: say so whenever you mention one.",
            readOnly: true,
            ("query", Text("Words in the name, the category or the description."), false),
            ("approved", Bool("true = only approved, false = only drafts; both by default."), false)),
        Tool("save_price_draft", "Save a draft price",
            "Adds an item to the price list as a draft, or changes a draft (give its id; only the fields you give change, null empties one). " +
            "The user approves it himself on the Price list page. An approved item cannot be changed from here: tell the user what you would change, or write it in a discussion. " +
            "Do not present your estimate as a market fact: put the basis in the description or a discussion. Needs a key that may take part in discussions.",
            readOnly: false,
            [
                ("id", Text("The draft's id from list_prices; leave out for a new item."), false),
                ("name", Text($"What is sold, up to {PriceList.MaxName} characters. Needed for a new item."), false),
                ("category", Text("Heading in the list, e.g. \"Websites\". Use one already in the list when it fits."), false),
                ("description", Text($"What is included and what is not, up to {PriceList.MaxDescription} characters."), false),
                .. PriceNumbers.Select(n => (n.Name, Money(n.Description), false)),
                ("currency", Choice("ILS by default.", PriceList.Currencies), false),
                ("extras", Text("What the client pays for besides: domain, messages, subscriptions."), false),
                ("terms", Text("When and how it is paid, how many corrections are included."), false),
            ]),
    ];

    private static readonly (string Name, string Description, Action<ServiceOffer, decimal?> Set)[] PriceNumbers =
    [
        ("priceFrom", "The usual price, from (or the fixed price).", (o, v) => o.PriceFrom = v),
        ("priceTo", "The usual price, to.", (o, v) => o.PriceTo = v),
        ("firstPrice", "The price for the first clients.", (o, v) => o.FirstPrice = v),
        ("monthlyFrom", "Payment every month, from (or fixed).", (o, v) => o.MonthlyFrom = v),
        ("monthlyTo", "Payment every month, to.", (o, v) => o.MonthlyTo = v),
        ("hourlyRate", "Price of an hour.", (o, v) => o.HourlyRate = v),
        ("hoursFrom", "Hours of work, from.", (o, v) => o.HoursFrom = v),
        ("hoursTo", "Hours of work, to.", (o, v) => o.HoursTo = v),
    ];

    private async Task<object> ListPrices(JsonObject a, CancellationToken ct)
    {
        var query = db.ServiceOffers.AsNoTracking().Where(o => o.IsActive);
        if (BoolArg(a, "approved") is { } approved) query = query.Where(o => o.Approved == approved);
        if (Str(a, "query")?.ToLower() is { } words)
            query = query.Where(o => o.Name.ToLower().Contains(words) || (o.Category != null && o.Category.ToLower().Contains(words))
                                     || (o.Description != null && o.Description.ToLower().Contains(words)));
        var list = await query.OrderBy(o => o.SortOrder).ThenBy(o => o.Name).ToListAsync(ct);
        return new
        {
            count = list.Count,
            note = "Only approved prices may be told to clients. The user approves them on the Price list page.",
            prices = list.Select(PriceView),
        };
    }

    private async Task<object> SavePriceDraft(Caller c, JsonObject a, CancellationToken ct)
    {
        Require(c.Requests, "suggest prices");
        RequireEditor(c, "suggest prices");
        ServiceOffer o;
        if (GuidArg(a, "id") is { } id)
        {
            o = await db.ServiceOffers.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new ToolProblem("No item with that id: look it up with list_prices.");
            if (o.Approved) throw new ToolProblem($"“{o.Name}” is approved by the user, so only he changes it on the Price list page. Tell him what you would change, or write it in a discussion.");
            if (a.ContainsKey("name")) o.Name = Str(a, "name") ?? "";
        }
        else
        {
            var name = Str(a, "name") ?? throw new ToolProblem("Give the name of a new item, or the id of a draft.");
            var lower = name.ToLower();
            if (await db.ServiceOffers.AsNoTracking().FirstOrDefaultAsync(x => x.Name.ToLower() == lower, ct) is { } same)
                return new { saved = false, note = "An item with this name is already in the list. To change it, give its id (drafts only).", price = PriceView(same) };
            o = new ServiceOffer { Name = name, SortOrder = (await db.ServiceOffers.MaxAsync(x => (int?)x.SortOrder, ct) ?? 0) + 1 };
            db.ServiceOffers.Add(o);
        }
        if (a.ContainsKey("category")) o.Category = Str(a, "category");
        if (a.ContainsKey("description")) o.Description = Str(a, "description");
        if (a.ContainsKey("extras")) o.Extras = Str(a, "extras");
        if (a.ContainsKey("terms")) o.Terms = Str(a, "terms");
        if (Str(a, "currency") is { } currency) o.Currency = currency.ToUpperInvariant();
        foreach (var n in PriceNumbers)
            if (a.ContainsKey(n.Name)) n.Set(o, DecimalArg(a, n.Name));
        if (PriceList.Check(o) is { } error) throw new ToolProblem(error);

        await CheckDailyLimit(c, 1, ct);
        var added = db.Entry(o).State == EntityState.Added;
        PriceList.Track(db, o, c.TokenName, byUser: false);
        Audit(c, "save_price_draft", "price", o.Id, o.Name, added ? "added as a draft" : "changed the draft");
        await db.SaveChangesAsync(ct);
        return new { saved = true, note = "A draft: the user approves it on the Price list page.", price = PriceView(o) };
    }

    private static object PriceView(ServiceOffer o) => new
    {
        id = o.Id, category = o.Category, name = o.Name, description = o.Description, approved = o.Approved, active = o.IsActive, currency = o.Currency,
        firstPrice = o.FirstPrice, priceFrom = o.PriceFrom, priceTo = o.PriceTo, monthlyFrom = o.MonthlyFrom, monthlyTo = o.MonthlyTo,
        hourlyRate = o.HourlyRate, hoursFrom = o.HoursFrom, hoursTo = o.HoursTo, days = o.Days, extras = o.Extras, terms = o.Terms,
    };
}
