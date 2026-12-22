using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using SmartCRM.API.Controllers;

namespace SmartCRM.Tests;

/// <summary>The MCP tool check_website: the same website check as the card's "Check site" button, one or many at once.</summary>
public class McpSiteTests(CrmApp app) : IClassFixture<CrmApp>
{
    private record CreatedToken(string Token);
    private record CardView(Guid Id, string Status, int? Score, bool? Https, bool? MobileFriendly, bool? HasWhatsApp, int? CopyrightYear,
        DateTime? AuditedAt, string WebsiteState);

    private const string GoodSite = "<html><head><meta name=\"viewport\" content=\"width=device-width\"></head>" +
                                    "<body>© 2025 <a href=\"https://wa.me/972500000000\">WhatsApp</a><form><textarea></textarea></form></body></html>";

    private static string Unique(string s) => $"{s} {Guid.NewGuid():N}"[..(s.Length + 9)];
    private static string Host() => $"site-{Guid.NewGuid():N}"[..17] + ".example.com";

    private async Task<HttpClient> Key(HttpClient owner, bool businesses)
    {
        var res = await owner.PostJson("/api/tokens", new { name = "Muse", rights = new { notes = false, businesses, tasks = false } });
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

    private static List<JsonElement> Results(JsonElement e) => e.GetProperty("results").EnumerateArray().ToList();
    private static Guid Id(JsonElement e) => Guid.Parse(e.GetProperty("id").GetString()!);

    private static async Task<Guid> Add(HttpClient muse, object business)
    {
        var (b, text, failed) = await Call(muse, "add_business", business);
        Assert.False(failed, text);
        return Id(b);
    }

    [Fact]
    public async Task A_check_fills_the_card_like_the_button_keeps_a_hand_set_score_and_is_not_repeated_too_soon()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var muse = await Key(manager, businesses: true);
        var host = Host();
        app.Sites.Sites[host] = GoodSite;
        var id = await Add(muse, new { name = Unique("Checked salon"), website = host, score = 70 });

        var (answer, text, failed) = await Call(muse, "check_website", new { businessId = id.ToString() });
        Assert.False(failed, text);
        Assert.Equal(1, answer.GetProperty("checked").GetInt32());
        var r = Assert.Single(Results(answer));
        Assert.Equal("checked", r.GetProperty("result").GetString());
        Assert.True(r.GetProperty("reachable").GetBoolean());
        Assert.Contains(r.GetProperty("changes").EnumerateArray(), x => x.GetString() == "WhatsApp button: unknown → yes");
        Assert.Contains(r.GetProperty("changes").EnumerateArray(), x => x.GetString() == "stage: Found → Researched");
        Assert.NotEmpty(r.GetProperty("findings").EnumerateArray());
        Assert.Equal(70, r.GetProperty("score").GetInt32());

        var card = await (await manager.GetAsync($"/api/prospects/{id}")).Read<CardView>();
        Assert.Equal("Researched", card.Status);
        Assert.Equal(70, card.Score);
        Assert.True(card.Https);
        Assert.True(card.MobileFriendly);
        Assert.True(card.HasWhatsApp);
        Assert.Equal(2025, card.CopyrightYear);
        Assert.NotNull(card.AuditedAt);

        // Checked a moment ago: skipped, unless forced
        var (again, _, _) = await Call(muse, "check_website", new { businessId = id.ToString() });
        Assert.Equal("skippedFresh", Results(again)[0].GetProperty("result").GetString());
        Assert.Equal(card.AuditedAt, (await (await manager.GetAsync($"/api/prospects/{id}")).Read<CardView>()).AuditedAt);
        var (forced, _, _) = await Call(muse, "check_website", new { businessId = id.ToString(), force = true });
        Assert.Equal("checked", Results(forced)[0].GetProperty("result").GetString());
        Assert.Empty(Results(forced)[0].GetProperty("changes").EnumerateArray());

        var actions = await (await manager.GetAsync("/api/tokens/actions?limit=200")).Read<List<JsonElement>>();
        Assert.Equal(2, actions.Count(x => x.GetProperty("tool").GetString() == "check_website" && x.GetProperty("objectId").GetString() == id.ToString()));
    }

    [Fact]
    public async Task A_batch_answers_for_each_business_and_an_empty_website_never_becomes_no_website()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var muse = await Key(manager, businesses: true);
        var good = Host();
        app.Sites.Sites[good] = GoodSite;
        var withSite = await Add(muse, new { name = Unique("Good site"), website = good });
        var broken = await Add(muse, new { name = Unique("Broken site"), website = Host() });
        var noSite = await Add(muse, new { name = Unique("No site listed") });
        var missing = Guid.NewGuid();

        var (answer, text, failed) = await Call(muse, "check_website", new { businessIds = new[] { withSite, broken, noSite, missing }.Select(x => x.ToString()) });
        Assert.False(failed, text);
        Assert.Equal(4, answer.GetProperty("count").GetInt32());
        Assert.Equal(2, answer.GetProperty("checked").GetInt32());
        Assert.Equal(1, answer.GetProperty("noWebsiteListed").GetInt32());
        Assert.Equal(1, answer.GetProperty("notFound").GetInt32());
        var byId = Results(answer).ToDictionary(Id);
        Assert.True(byId[withSite].GetProperty("reachable").GetBoolean());
        Assert.False(byId[broken].GetProperty("reachable").GetBoolean());
        Assert.False(string.IsNullOrEmpty(byId[broken].GetProperty("error").GetString()));
        Assert.Contains("The site does not open", byId[broken].GetProperty("findings").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal("noWebsiteListed", byId[noSite].GetProperty("result").GetString());
        Assert.Contains("does not mean it has none", byId[noSite].GetProperty("note").GetString());
        Assert.Equal("notFound", byId[missing].GetProperty("result").GetString());

        var card = await (await manager.GetAsync($"/api/prospects/{noSite}")).Read<CardView>();
        Assert.Equal("Unknown", card.WebsiteState);
        Assert.Null(card.AuditedAt);
    }

    [Fact]
    public async Task Slow_sites_time_out_one_by_one_and_what_does_not_fit_comes_back_as_not_checked()
    {
        var (timeout, budget) = (McpController.SiteTimeout, McpController.SiteBudget);
        McpController.SiteTimeout = TimeSpan.FromSeconds(2);
        McpController.SiteBudget = TimeSpan.FromSeconds(3);
        try
        {
            var manager = await app.ClientFor(CrmApp.Manager);
            var muse = await Key(manager, businesses: true);
            var ids = new List<Guid>();
            for (var i = 0; i < 7; i++)
            {
                var host = Host();
                app.Sites.Sites[host] = FakeSiteFetcher.Hangs;
                ids.Add(await Add(muse, new { name = Unique("Slow site"), website = host }));
            }

            var (answer, text, failed) = await Call(muse, "check_website", new { businessIds = ids.Select(x => x.ToString()) });
            Assert.False(failed, text);
            // Five at a time: the first five give up after 2 s (written down as not answering), the last two are cut at 3 s
            Assert.Equal(5, answer.GetProperty("checked").GetInt32());
            Assert.Equal(2, answer.GetProperty("notChecked").GetInt32());
            Assert.All(Results(answer).Where(r => r.GetProperty("result").GetString() == "checked"),
                r => Assert.Contains("did not answer", r.GetProperty("error").GetString()));
            var notChecked = Results(answer).Where(r => r.GetProperty("result").GetString() == "notChecked").Select(Id).ToList();
            foreach (var id in notChecked)
                Assert.Null((await (await manager.GetAsync($"/api/prospects/{id}")).Read<CardView>()).AuditedAt);
        }
        finally
        {
            (McpController.SiteTimeout, McpController.SiteBudget) = (timeout, budget);
        }
    }

    [Fact]
    public async Task Wrong_arguments_and_keys_without_the_right_are_refused()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var muse = await Key(manager, businesses: true);
        var (_, none, noneFailed) = await Call(muse, "check_website");
        Assert.True(noneFailed);
        Assert.Contains("businessId or businessIds", none);
        var (_, many, manyFailed) = await Call(muse, "check_website", new { businessIds = Enumerable.Range(0, 21).Select(_ => Guid.NewGuid().ToString()) });
        Assert.True(manyFailed);
        Assert.Contains("Up to 20", many);
        var (_, bad, badFailed) = await Call(muse, "check_website", new { businessIds = new object[] { "not an id" } });
        Assert.True(badFailed);
        Assert.Contains("must be business ids", bad);

        var reader = await Key(manager, businesses: false);
        var (_, refused, refusedFailed) = await Call(reader, "check_website", new { businessId = Guid.NewGuid().ToString() });
        Assert.True(refusedFailed);
        Assert.Contains("may not add or change businesses", refused);
    }
}
