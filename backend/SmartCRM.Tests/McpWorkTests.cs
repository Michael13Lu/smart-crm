using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using SmartCRM.Core.Entities;

namespace SmartCRM.Tests;

/// <summary>The MCP tools that read clients, orders and Find work listings.</summary>
public class McpWorkTests(CrmApp app) : IClassFixture<CrmApp>
{
    private record CreatedToken(string Token);
    private record Created(Guid Id);

    private static string Unique(string s) => $"{s} {Guid.NewGuid():N}"[..(s.Length + 9)];

    private async Task<HttpClient> ReadOnlyKey(HttpClient owner)
    {
        var res = await owner.PostJson("/api/tokens", new { name = "Muse" });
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

    private static List<JsonElement> Items(JsonElement e, string name) => e.GetProperty(name).EnumerateArray().ToList();
    private static Guid Id(JsonElement e) => Guid.Parse(e.GetProperty("id").GetString()!);

    [Fact]
    public async Task Clients_and_orders_are_read_with_only_the_users_own_orders()
    {
        var admin = await app.ClientFor(CrmApp.Admin);
        var manager = await app.ClientFor(CrmApp.Manager);
        var company = Unique("Dental Group");
        var client = await (await manager.PostJson("/api/leads", new { name = "Dana Levi", email = $"{Guid.NewGuid():N}@example.com", company })).Read<Created>();
        var mine = await (await manager.PostJson("/api/projects", new
        {
            title = Unique("Booking bot"), currency = "USD", status = "BidSent", agreedPrice = 900, leadId = client.Id,
            responseDeadline = DateTime.UtcNow.AddHours(5), requirements = new string('r', 800),
        })).Read<Created>();
        var paid = await (await manager.PostJson("/api/projects", new { title = Unique("Old site"), currency = "USD", status = "Paid", leadId = client.Id })).Read<Created>();
        var others = await (await admin.PostJson("/api/projects", new { title = Unique("Admin's work"), currency = "USD", status = "Agreed", leadId = client.Id })).Read<Created>();

        var muse = await ReadOnlyKey(manager);
        var (found, text, failed) = await Call(muse, "search_clients", new { query = company });
        Assert.False(failed, text);
        var c = Assert.Single(Items(found, "clients"));
        Assert.Equal(client.Id, Id(c));
        var orders = Items(c, "orders").Select(Id).ToList();
        Assert.Contains(mine.Id, orders);
        Assert.Contains(paid.Id, orders);
        Assert.DoesNotContain(others.Id, orders);

        var (active, _, _) = await Call(muse, "list_orders", new { clientId = client.Id.ToString() });
        var order = Assert.Single(Items(active, "orders"));
        Assert.Equal(mine.Id, Id(order));
        Assert.Equal("bid_sent", order.GetProperty("status").GetString());
        Assert.Equal("Dana Levi", order.GetProperty("client").GetProperty("name").GetString());
        Assert.EndsWith("…(cut)", order.GetProperty("requirements").GetString());

        var (all, _, _) = await Call(muse, "list_orders", new { clientId = client.Id.ToString(), status = "all" });
        Assert.Equal(2, Items(all, "orders").Count);
        var (paidOnly, _, _) = await Call(muse, "list_orders", new { clientId = client.Id.ToString(), status = "paid" });
        Assert.Equal(paid.Id, Id(Assert.Single(Items(paidOnly, "orders"))));
        var (_, wrong, wrongError) = await Call(muse, "list_orders", new { status = "sleeping" });
        Assert.True(wrongError);
        Assert.Contains("status must be one of", wrong);

        // Another user's key sees the same client but none of the manager's orders
        var adminKey = await ReadOnlyKey(admin);
        var (forAdmin, _, _) = await Call(adminKey, "search_clients", new { query = company });
        Assert.Equal([others.Id], Items(Assert.Single(Items(forAdmin, "clients")), "orders").Select(Id));
        var (adminOrders, _, _) = await Call(adminKey, "list_orders", new { clientId = client.Id.ToString(), status = "all" });
        Assert.Equal([others.Id], Items(adminOrders, "orders").Select(Id));
    }

    [Fact]
    public async Task Find_work_listings_are_the_users_own_and_skipped_ones_stay_out()
    {
        var managerId = await app.UserId(CrmApp.Manager);
        var adminId = await app.UserId(CrmApp.Admin);
        var word = "Zq" + Guid.NewGuid().ToString("N")[..8];
        JobLead Listing(string userId, string title, int score, JobLeadStatus status) => new()
        {
            UserId = userId, Source = "Freelancer.com", ExternalId = Guid.NewGuid().ToString("N")[..12], Url = "https://www.freelancer.com/projects/x",
            Title = $"{title} {word}", Description = "Build a dashboard " + new string('d', 700), Skills = "C#, React",
            BudgetType = "fixed", BudgetMax = 500, Currency = "USD", BudgetUsd = 500, PostedAt = DateTime.UtcNow.AddHours(-2),
            Score = score, ScoreReasons = "skills match", Status = status, BidCount = 7,
        };
        var good = Listing(managerId, "Clinic dashboard", 82, JobLeadStatus.Interesting);
        var weak = Listing(managerId, "Small fix", 40, JobLeadStatus.New);
        var skipped = Listing(managerId, "Crypto bot", 90, JobLeadStatus.Skipped);
        var foreign = Listing(adminId, "Admin's listing", 95, JobLeadStatus.New);
        await app.WithDb(async db => { db.JobLeads.AddRange(good, weak, skipped, foreign); await db.SaveChangesAsync(); });

        var muse = await ReadOnlyKey(await app.ClientFor(CrmApp.Manager));
        var (found, text, failed) = await Call(muse, "search_find_work", new { query = word, sort = "score" });
        Assert.False(failed, text);
        Assert.Equal([good.Id, weak.Id], Items(found, "listings").Select(Id));
        var first = Items(found, "listings")[0];
        Assert.Equal(82, first.GetProperty("score").GetInt32());
        Assert.Equal("interesting", first.GetProperty("status").GetString());
        Assert.Equal(500, first.GetProperty("budget").GetProperty("usd").GetDecimal());
        Assert.EndsWith("…(cut)", first.GetProperty("description").GetString());

        var (strong, _, _) = await Call(muse, "search_find_work", new { query = word, minScore = 60 });
        Assert.Equal([good.Id], Items(strong, "listings").Select(Id));
        var (skippedOnly, _, _) = await Call(muse, "search_find_work", new { query = word, status = "skipped" });
        Assert.Equal([skipped.Id], Items(skippedOnly, "listings").Select(Id));
    }
}
