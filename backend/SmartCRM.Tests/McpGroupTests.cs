using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SmartCRM.Core.Entities;

namespace SmartCRM.Tests;

/// <summary>The MCP tools for groups of businesses (list_groups, add_group) and the role rule for every write.</summary>
public class McpGroupTests(CrmApp app) : IClassFixture<CrmApp>
{
    private record CreatedToken(string Token);
    private record Group(Guid Id, string Name);

    private static string Unique(string s) => $"{s} {Guid.NewGuid():N}"[..(s.Length + 9)];

    private async Task<HttpClient> Key(HttpClient owner, bool businesses, bool notes = false, bool tasks = false, bool orders = false)
    {
        var res = await owner.PostJson("/api/tokens", new { name = "Muse", rights = new { notes, businesses, tasks, orders } });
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

    private static List<JsonElement> Groups(JsonElement e) => e.GetProperty("groups").EnumerateArray().ToList();
    private static Guid Id(JsonElement e) => Guid.Parse(e.GetProperty("id").GetString()!);

    private async Task<int> CountNamed(string name)
    {
        var count = 0;
        var lower = name.ToLower();
        await app.WithDb(async db => count = await db.ProspectGroups.CountAsync(g => g.Name.ToLower() == lower));
        return count;
    }

    [Fact]
    public async Task List_groups_shows_the_default_groups_with_offers_and_hides_archived_ones()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var archivedName = Unique("Kiosks");
        var archived = await (await manager.PostJson("/api/prospect-groups", new { name = archivedName, isActive = true, needsBooking = false })).Read<Group>();
        await manager.PutAsync($"/api/prospect-groups/{archived.Id}", JsonContent(new { name = archivedName, isActive = false, needsBooking = false }));

        var reader = await Key(manager, businesses: false);
        var (list, text, failed) = await Call(reader, "list_groups");
        Assert.False(failed, text);
        foreach (var id in new[] { ProspectGroupDefaults.Clinic, ProspectGroupDefaults.Beauty, ProspectGroupDefaults.Professional, ProspectGroupDefaults.Auto })
        {
            var g = Assert.Single(Groups(list), x => Id(x) == id);
            Assert.True(g.GetProperty("isActive").GetBoolean());
            Assert.False(string.IsNullOrEmpty(g.GetProperty("offerEn").GetString()));
            Assert.False(string.IsNullOrEmpty(g.GetProperty("offerHe").GetString()));
            Assert.True(g.GetProperty("prospectCount").GetInt32() >= 0);
            Assert.InRange(g.GetProperty("typicalValue").GetInt32(), 0, 100);
        }
        Assert.Equal(80, Groups(list).Single(x => Id(x) == ProspectGroupDefaults.Clinic).GetProperty("typicalValue").GetInt32());
        Assert.DoesNotContain(Groups(list), x => Id(x) == archived.Id);

        var (all, _, _) = await Call(reader, "list_groups", new { includeInactive = true });
        Assert.False(Groups(all).Single(x => Id(x) == archived.Id).GetProperty("isActive").GetBoolean());
        // Active ones first
        var flags = Groups(all).Select(x => x.GetProperty("isActive").GetBoolean()).ToList();
        Assert.Equal(flags.OrderByDescending(f => f), flags);
    }

    [Fact]
    public async Task Add_group_makes_a_group_once_and_add_business_takes_it()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var muse = await Key(manager, businesses: true);
        var name = Unique("Barbers");

        var (added, text, failed) = await Call(muse, "add_group", new
        {
            name, needsBooking = true, typicalValue = 40, offerHe = "מערכת תורים", offerRu = "Онлайн-запись", offerEn = "Online booking",
            idempotencyKey = "group-" + name,
        });
        Assert.False(failed, text);
        Assert.True(added.GetProperty("created").GetBoolean());
        Assert.False(added.GetProperty("alreadyExists").GetBoolean());
        var id = Id(added);

        var (list, _, _) = await Call(muse, "list_groups");
        var listed = Assert.Single(Groups(list), g => Id(g) == id);
        Assert.Equal("Online booking", listed.GetProperty("offerEn").GetString());
        Assert.True(listed.GetProperty("needsBooking").GetBoolean());
        Assert.Equal(40, listed.GetProperty("typicalValue").GetInt32());
        var sorts = new List<(Guid, int)>();
        await app.WithDb(async db => sorts = await db.ProspectGroups.Select(g => new ValueTuple<Guid, int>(g.Id, g.SortOrder)).ToListAsync());
        Assert.Equal(sorts.Max(s => s.Item2), sorts.Single(s => s.Item1 == id).Item2);

        var (business, businessText, businessFailed) = await Call(muse, "add_business", new { name = Unique("Cut & Co"), group = name.ToUpperInvariant() });
        Assert.False(businessFailed, businessText);
        Assert.True(business.GetProperty("created").GetBoolean());

        // The same name in another case: the existing group, no second one, offers left alone
        var (again, _, againFailed) = await Call(muse, "add_group", new { name = name.ToLowerInvariant(), offerEn = "Something else" });
        Assert.False(againFailed);
        Assert.Equal(id, Id(again));
        Assert.True(again.GetProperty("alreadyExists").GetBoolean());
        Assert.False(again.GetProperty("created").GetBoolean());
        Assert.Contains("left as they were", again.GetProperty("note").GetString());
        Assert.Equal(1, await CountNamed(name));
        var (after, _, _) = await Call(muse, "list_groups");
        Assert.Equal("Online booking", Groups(after).Single(g => Id(g) == id).GetProperty("offerEn").GetString());

        var (repeat, _, _) = await Call(muse, "add_group", new { name, idempotencyKey = "group-" + name });
        Assert.True(repeat.GetProperty("created").GetBoolean());
        Assert.Equal(id, Id(repeat));
        var actions = await (await manager.GetAsync("/api/tokens/actions?limit=200")).Read<List<JsonElement>>();
        Assert.Single(actions, x => x.GetProperty("tool").GetString() == "add_group" && x.GetProperty("objectId").GetString() == id.ToString());
    }

    [Fact]
    public async Task Two_adds_of_the_same_name_at_once_make_one_group()
    {
        var muse = await Key(await app.ClientFor(CrmApp.Manager), businesses: true);
        var name = Unique("Florists");
        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(i =>
            Call(muse, "add_group", new { name = i % 2 == 0 ? name : name.ToUpperInvariant() })));
        Assert.All(results, r => Assert.False(r.IsError, r.Text));
        Assert.Single(results, r => r.Json.GetProperty("created").GetBoolean());
        Assert.Single(results.Select(r => Id(r.Json)).Distinct());
        Assert.Equal(1, await CountNamed(name));
    }

    [Fact]
    public async Task An_archived_group_is_not_made_again_and_the_answer_says_what_to_do()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var name = Unique("Bakeries");
        var group = await (await manager.PostJson("/api/prospect-groups", new { name, isActive = true, needsBooking = false })).Read<Group>();
        await manager.PutAsync($"/api/prospect-groups/{group.Id}", JsonContent(new { name, isActive = false, needsBooking = false }));

        var muse = await Key(manager, businesses: true);
        var (answer, _, failed) = await Call(muse, "add_group", new { name });
        Assert.False(failed);
        Assert.Equal(group.Id, Id(answer));
        Assert.True(answer.GetProperty("alreadyExists").GetBoolean());
        Assert.False(answer.GetProperty("isActive").GetBoolean());
        Assert.Contains("archived", answer.GetProperty("note").GetString());
        Assert.Equal(1, await CountNamed(name));
    }

    [Fact]
    public async Task Wrong_arguments_and_keys_without_the_right_are_refused()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var muse = await Key(manager, businesses: true);
        foreach (var (args, words) in new (object, string)[]
                 {
                     (new { name = "  " }, "Enter the group name"),
                     (new { name = new string('n', 101) }, "too long (100"),
                     (new { name = Unique("Long offer"), offerRu = new string('o', 601) }, "too long (600"),
                     (new { name = Unique("Value"), typicalValue = 101 }, "between 0 and 100"),
                     (new { name = Unique("Value"), typicalValue = -1 }, "between 0 and 100"),
                 })
        {
            var (_, text, failed) = await Call(muse, "add_group", args);
            Assert.True(failed);
            Assert.Contains(words, text);
        }

        var reader = await Key(manager, businesses: false);
        var (_, refused, refusedError) = await Call(reader, "add_group", new { name = Unique("Nope") });
        Assert.True(refusedError);
        Assert.Contains("may not add or change businesses", refused);
        Assert.False((await Call(reader, "list_groups")).IsError);
    }

    [Fact]
    public async Task A_viewer_writes_through_a_key_only_what_the_site_lets_a_viewer_write()
    {
        var viewer = await app.ClientFor(CrmApp.Viewer);
        var key = await Key(viewer, businesses: true, notes: true, tasks: true, orders: true);

        foreach (var (tool, args) in new (string, object)[]
                 {
                     ("add_group", new { name = Unique("Viewer group") }),
                     ("add_business", new { name = Unique("Viewer business") }),
                     ("add_businesses", new { businesses = new[] { new { name = Unique("Viewer batch") } } }),
                     ("update_business", new { id = Guid.NewGuid().ToString(), city = "Haifa" }),
                     ("record_contact", new { businessId = Guid.NewGuid().ToString(), channel = "phone", summary = "Hi" }),
                     ("add_task", new { title = "Viewer task" }),
                     ("save_outreach_draft", new { businessId = Guid.NewGuid().ToString(), text = "Hi" }),
                     ("check_website", new { businessId = Guid.NewGuid().ToString() }),
                     ("convert_to_client", new { businessId = Guid.NewGuid().ToString() }),
                     ("add_order", new { title = "Viewer order" }),
                     ("update_order", new { orderId = Guid.NewGuid().ToString(), nextAction = "x" }),
                     ("add_characteristic", new { name = "Viewer trait" }),
                     ("propose_characteristics", new { cards = new[] { new { name = "Viewer card", why = "x" } } }),
                     ("add_card_argument", new { cardId = Guid.NewGuid().ToString(), text = "x" }),
                     ("set_characteristics", new { businessId = Guid.NewGuid().ToString(), values = new { Parking = "yes" } }),
                 })
        {
            var (_, text, failed) = await Call(key, tool, args);
            Assert.True(failed, tool);
            Assert.Contains("only an Admin or a Manager", text);
        }

        // Notes and reading are open to every role, as on the site
        var (note, noteText, noteFailed) = await Call(key, "add_note", new { text = "A viewer's thought " + Guid.NewGuid() });
        Assert.False(noteFailed, noteText);
        Assert.False((await Call(key, "list_groups")).IsError);
        Assert.False((await Call(key, "get_today")).IsError);
        Assert.False((await Call(key, "get_income_summary")).IsError);
        Assert.False((await Call(key, "list_characteristics")).IsError);
    }

    private static StringContent JsonContent(object body) =>
        new(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
}
