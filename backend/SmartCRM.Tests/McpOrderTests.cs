using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace SmartCRM.Tests;

/// <summary>The MCP tools for clients and orders: convert_to_client, add_order, update_order and get_income_summary.</summary>
public class McpOrderTests(CrmApp app) : IClassFixture<CrmApp>
{
    private record CreatedToken(string Token);

    private static string Unique(string s) => $"{s} {Guid.NewGuid():N}"[..(s.Length + 9)];

    /// <summary>A made-up currency, so the income of one test is not mixed with others.</summary>
    private static string Currency() => "Q" + string.Concat(Guid.NewGuid().ToString("N").Where(char.IsLetter).Take(2)).ToUpperInvariant().PadRight(2, 'X');

    private async Task<HttpClient> Key(HttpClient owner, bool orders = true, bool businesses = true)
    {
        var res = await owner.PostJson("/api/tokens", new { name = "Muse", rights = new { notes = false, businesses, tasks = false, orders } });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await res.Read<CreatedToken>()).Token);
        return client;
    }

    private static async Task<(JsonElement Json, string Text, bool IsError)> Call(HttpClient c, string tool, object? arguments = null)
    {
        var message = JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name = tool, arguments = arguments ?? new { } } });
        var res = await c.PostAsync("/mcp", new StringContent(message, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var result = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement.GetProperty("result").Clone();
        var text = result.GetProperty("content")[0].GetProperty("text").GetString()!;
        var isError = result.GetProperty("isError").GetBoolean();
        return (isError ? default : JsonDocument.Parse(text).RootElement.Clone(), text, isError);
    }

    private static async Task<JsonElement> Ok(HttpClient c, string tool, object arguments)
    {
        var (json, text, failed) = await Call(c, tool, arguments);
        Assert.False(failed, text);
        return json;
    }

    private static string S(JsonElement e, string name) => e.GetProperty(name).GetString()!;

    [Fact]
    public async Task A_business_becomes_a_client_once_can_be_marked_won_and_gets_an_order()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var muse = await Key(manager);
        var name = Unique("Salon to client");
        var business = S(await Ok(muse, "add_business", new { name, phone = "050-1234567", status = "Replied", nextContactAt = "2030-01-01T09:00:00Z" }), "id");

        var first = await Ok(muse, "convert_to_client", new { businessId = business });
        Assert.True(first.GetProperty("created").GetBoolean());
        Assert.Equal("Replied", S(first, "businessStatus"));
        var clientId = S(first, "clientId");

        var second = await Ok(muse, "convert_to_client", new { businessId = business, markWon = true });
        Assert.False(second.GetProperty("created").GetBoolean());
        Assert.Equal(clientId, S(second, "clientId"));
        Assert.Equal("Won", S(second, "businessStatus"));
        var card = await (await manager.GetAsync($"/api/prospects/{business}")).Read<JsonElement>();
        Assert.Equal("Won", S(card, "status"));
        Assert.Equal(JsonValueKind.Null, card.GetProperty("nextContactAt").ValueKind);
        Assert.Equal(clientId, S(card, "leadId"));

        var order = await Ok(muse, "add_order", new { title = Unique("Booking site"), businessId = business, status = "agreed", agreedPrice = 2500, currency = "usd", dueDate = "2030-02-01T00:00:00Z" });
        Assert.Equal("agreed", S(order, "status"));
        Assert.Equal(clientId, S(order.GetProperty("client"), "id"));
        Assert.Equal("USD", S(order, "currency"));
        var detail = await (await manager.GetAsync($"/api/projects/{S(order, "id")}")).Read<JsonElement>();
        Assert.Equal("Agreed", S(detail, "status"));
        Assert.Contains(detail.GetProperty("logEntries").EnumerateArray(), e => S(e, "summary") == "Card created — Agreed" && S(e, "details") == "By Muse (AI assistant)");

        // The order is the key owner's own: another user does not see it
        var admin = await app.ClientFor(CrmApp.Admin);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/projects/{S(order, "id")}")).StatusCode);
        var adminKey = await Key(admin);
        var (_, foreign, foreignFailed) = await Call(adminKey, "update_order", new { orderId = S(order, "id"), nextAction = "Hijack" });
        Assert.True(foreignFailed);
        Assert.Contains("No order with that id", foreign);
    }

    [Fact]
    public async Task Payments_follow_the_site_rules_are_not_counted_twice_and_show_in_the_income_summary()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var muse = await Key(manager);
        var currency = Currency();
        var order = await Ok(muse, "add_order", new { title = Unique("Landing page"), status = "in_progress", agreedPrice = 1000, currency, idempotencyKey = Guid.NewGuid().ToString() });
        var id = S(order, "id");

        var pre = await Ok(muse, "update_order", new { orderId = id, payment = 300, paymentKind = "prepayment", paymentNote = "Bit" });
        Assert.Equal("received", S(pre, "prepayment"));
        Assert.Equal(300, pre.GetProperty("paid").GetDecimal());

        var delivered = await Ok(muse, "update_order", new { orderId = id, status = "delivered", payment = 400 });
        Assert.Equal("delivered", S(delivered, "status"));
        Assert.Equal(700, delivered.GetProperty("paid").GetDecimal());
        Assert.Contains(delivered.GetProperty("changes").EnumerateArray(), x => x.GetString() == "stage: in_progress → delivered");

        var key = Guid.NewGuid().ToString();
        var last = await Ok(muse, "update_order", new { orderId = id, payment = 300, idempotencyKey = key });
        Assert.Equal("paid", S(last, "status"));
        Assert.Equal(1000, last.GetProperty("paid").GetDecimal());
        var again = await Ok(muse, "update_order", new { orderId = id, payment = 300, idempotencyKey = key });
        Assert.Equal(last.GetRawText(), again.GetRawText());

        var detail = await (await manager.GetAsync($"/api/projects/{id}")).Read<JsonElement>();
        Assert.Equal("Paid", S(detail, "status"));
        Assert.Equal(1000, detail.GetProperty("paidAmount").GetDecimal());
        var payments = detail.GetProperty("logEntries").EnumerateArray().Where(e => S(e, "type") == "Payment").ToList();
        Assert.Equal(3, payments.Count);
        Assert.Contains(payments, e => S(e, "details") == "Bit — Muse (AI assistant)");

        var income = await Ok(muse, "get_income_summary", new { months = 1 });
        var mine = Assert.Single(income.GetProperty("currencies").EnumerateArray(), x => S(x, "currency") == currency);
        Assert.Equal(1000, mine.GetProperty("received").GetDecimal());
        Assert.Equal(3, mine.GetProperty("payments").GetInt32());
        Assert.Equal(1, mine.GetProperty("ordersPaid").GetInt32());
        Assert.Equal(1000, mine.GetProperty("thisMonth").GetDecimal());
    }

    [Fact]
    public async Task A_final_payment_closes_a_delivered_order_below_the_price_and_owed_money_shows_until_then()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var muse = await Key(manager);
        var currency = Currency();
        var id = S(await Ok(muse, "add_order", new { title = Unique("Fix"), status = "delivered", agreedPrice = 500, currency, expectedPaymentAt = "2020-01-01T00:00:00Z" }), "id");

        var owed = Assert.Single((await Ok(muse, "get_income_summary", new { })).GetProperty("currencies").EnumerateArray(), x => S(x, "currency") == currency);
        Assert.Equal(500, owed.GetProperty("awaitingPayment").GetDecimal());
        Assert.Equal(500, owed.GetProperty("overdue").GetDecimal());

        var closed = await Ok(muse, "update_order", new { orderId = id, payment = 450, paymentKind = "final" });
        Assert.Equal("paid", S(closed, "status"));
        Assert.Equal(450, closed.GetProperty("paid").GetDecimal());
    }

    [Fact]
    public async Task Wrong_arguments_and_keys_without_the_right_are_refused()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var muse = await Key(manager);
        var id = S(await Ok(muse, "add_order", new { title = Unique("Refusals") }), "id");

        async Task Refused(HttpClient key, string tool, object args, string expected)
        {
            var (_, text, failed) = await Call(key, tool, args);
            Assert.True(failed, text);
            Assert.True(text.Contains(expected), $"{tool}: {text}");
        }

        await Refused(muse, "update_order", new { orderId = id }, "Nothing to change");
        await Refused(muse, "update_order", new { orderId = id, payment = -5 }, "greater than zero");
        await Refused(muse, "update_order", new { orderId = id, paymentKind = "final" }, "Give payment");
        await Refused(muse, "update_order", new { orderId = id, payment = 10, paymentDate = "2099-01-01T00:00:00Z" }, "cannot be in the future");
        await Refused(muse, "update_order", new { orderId = id, title = (string?)null }, "title cannot be cleared");
        await Refused(muse, "update_order", new { orderId = id, status = "done" }, "status must be one of");
        await Refused(muse, "update_order", new { orderId = id, agreedPrice = "a lot" }, "agreedPrice must be a number");
        await Refused(muse, "add_order", new { title = "x", currency = "EURO" }, "3-letter code");

        var notClient = S(await Ok(muse, "add_business", new { name = Unique("Not a client") }), "id");
        await Refused(muse, "add_order", new { title = "x", businessId = notClient }, "convert_to_client first");

        var noOrders = await Key(manager, orders: false);
        await Refused(noOrders, "add_order", new { title = "x" }, "may not add clients and orders");
        await Refused(noOrders, "convert_to_client", new { businessId = notClient }, "may not add clients and orders");
        var noBusinesses = await Key(manager, businesses: false);
        await Refused(noBusinesses, "convert_to_client", new { businessId = notClient, markWon = true }, "may not change businesses");

        // Reading the income needs no write right
        Assert.False((await Call(noOrders, "get_income_summary")).IsError);
    }
}
