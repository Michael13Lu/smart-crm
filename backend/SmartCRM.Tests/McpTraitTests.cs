using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace SmartCRM.Tests;

/// <summary>
/// The MCP tools for characteristics: list, add, mark a business, and search by them; and the brainstorm board, where an
/// assistant proposes and argues, and only a person accepts.
/// </summary>
public class McpTraitTests(CrmApp app) : IClassFixture<CrmApp>
{
    private record CreatedToken(string Token);
    private record BusinessTrait(Guid TraitId, string Name, string? Value, string? UpdatedBy, bool ByAssistant, string? Source);

    private static string Unique(string s) => $"{s} {Guid.NewGuid():N}"[..(s.Length + 9)];

    private async Task<HttpClient> Key(HttpClient owner, bool businesses = true)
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

    private static async Task<JsonElement> Ok(HttpClient c, string tool, object arguments)
    {
        var (json, text, failed) = await Call(c, tool, arguments);
        Assert.False(failed, text);
        return json;
    }

    private static async Task<string> Refused(HttpClient c, string tool, object arguments)
    {
        var (_, text, failed) = await Call(c, tool, arguments);
        Assert.True(failed, text);
        return text;
    }

    private static string S(JsonElement e, string name) => e.GetProperty(name).GetString()!;

    /// <summary>The person accepts the card on the site: then it is a characteristic.</summary>
    private static async Task Accept(HttpClient person, JsonElement card)
    {
        var res = await person.PostAsync($"/api/trait-ideas/{S(card, "cardId")}/accept", null);
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
    }

    /// <summary>A characteristic the person adds on the site.</summary>
    private static async Task SiteTrait(HttpClient person, string name, string kind, string[]? options = null, Guid? groupId = null)
    {
        var res = await person.PostJson("/api/prospect-traits", new { name, kind, options, groupId });
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
    }
    private static List<string> Ids(JsonElement search) => search.GetProperty("businesses").EnumerateArray().Select(b => S(b, "id")).ToList();

    [Fact]
    public async Task Muse_defines_characteristics_marks_businesses_and_finds_who_is_not_checked()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var muse = await Key(manager);
        var parkingName = Unique("Parking");
        // For all businesses the person decides: it goes on the board as a card
        var card = await Ok(muse, "add_characteristic", new { name = parkingName, why = "No parking: clients come by bus" });
        Assert.True(card.GetProperty("proposed").GetBoolean());
        Assert.Equal("All businesses", S(card, "board"));
        Assert.Equal("proposed", S(card, "status"));
        Assert.Contains("set_characteristics cannot use it", S(card, "note"));
        var onBoard = await Ok(muse, "add_characteristic", new { name = parkingName.ToLower() });
        Assert.True(onBoard.GetProperty("alreadyOnBoard").GetBoolean());
        Assert.Equal(S(card, "cardId"), S(onBoard, "cardId"));
        await Accept(manager, card);
        var again = await Ok(muse, "add_characteristic", new { name = parkingName.ToLower() });
        Assert.True(again.GetProperty("alreadyExists").GetBoolean());
        Assert.Equal("yes_no", S(again, "kind"));
        var styleName = Unique("Style");
        await SiteTrait(manager, styleName, "choice", ["Modern", "Classic"]);
        var staffName = Unique("Staff");
        await SiteTrait(manager, staffName, "number");

        var listed = await Ok(muse, "list_characteristics", new { });
        Assert.Contains(listed.GetProperty("characteristics").EnumerateArray(), t => S(t, "name") == styleName && t.GetProperty("options").GetArrayLength() == 2);

        var city = Unique("Town");
        var a = S(await Ok(muse, "add_business", new { name = Unique("Salon A"), city }), "id");
        var b = S(await Ok(muse, "add_business", new { name = Unique("Salon B"), city }), "id");

        var set = await Ok(muse, "set_characteristics", new { businessId = a, values = new Dictionary<string, object?> { [parkingName] = true, [styleName] = "classic", [staffName] = 4 }, source = "The website, about page" });
        Assert.Equal(3, set.GetProperty("changes").GetArrayLength());
        Assert.Contains(set.GetProperty("changes").EnumerateArray(), x => x.GetString() == $"{styleName}: not checked → Classic");

        // One wrong value: nothing changes
        var bad = await Refused(muse, "set_characteristics", new { businessId = b, values = new Dictionary<string, object?> { [parkingName] = "yes", [styleName] = "Retro", ["Nonexistent"] = "x" } });
        Assert.Contains("Nothing changed", bad);
        Assert.Contains("one of: Modern, Classic", bad);
        Assert.Contains("“Nonexistent”: this business has no such characteristic", bad);
        var bTraits = await (await manager.GetAsync($"/api/prospects/{b}/traits")).Read<List<BusinessTrait>>();
        Assert.All(bTraits, t => Assert.Null(t.Value));

        // Search: who is checked, who is not
        var notChecked = Ids(await Ok(muse, "search_businesses", new { city, characteristic = parkingName, characteristicValue = "not_checked" }));
        Assert.Equal([b], notChecked);
        Assert.Equal([a], Ids(await Ok(muse, "search_businesses", new { city, characteristic = parkingName, characteristicValue = "yes" })));
        Assert.Equal([a], Ids(await Ok(muse, "search_businesses", new { city, characteristic = staffName, characteristicValue = "4" })));
        Assert.Contains("characteristicValue", await Refused(muse, "search_businesses", new { characteristic = parkingName }));

        // get_business shows them; the site shows who marked them
        var business = await Ok(muse, "get_business", new { id = b });
        Assert.All(business.GetProperty("characteristics").EnumerateArray().Where(t => S(t, "name") == parkingName), t => Assert.Equal("not_checked", S(t, "value")));
        var aTraits = await (await manager.GetAsync($"/api/prospects/{a}/traits")).Read<List<BusinessTrait>>();
        Assert.Equal("Muse (AI assistant)", aTraits.Single(t => t.Name == parkingName).UpdatedBy);
        Assert.True(aTraits.Single(t => t.Name == parkingName).ByAssistant);
        Assert.Equal("The website, about page", aTraits.Single(t => t.Name == parkingName).Source);

        // null makes it not checked again
        var cleared = await Ok(muse, "set_characteristics", new { businessId = a, values = new Dictionary<string, object?> { [parkingName] = null } });
        Assert.Contains(parkingName, cleared.GetProperty("notChecked").EnumerateArray().Select(x => x.GetString()));

        var actions = await (await manager.GetAsync("/api/tokens/actions?limit=200")).Read<List<JsonElement>>();
        Assert.Contains(actions, x => x.GetProperty("tool").GetString() == "set_characteristics" && x.GetProperty("objectId").GetString() == a);
        Assert.Contains(actions, x => x.GetProperty("tool").GetString() == "add_characteristic" && x.GetProperty("objectId").GetString() == S(card, "cardId"));
    }

    [Fact]
    public async Task Group_and_one_business_characteristics_and_keys_without_the_right()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var muse = await Key(manager);
        var groupName = Unique("Bakeries");
        await Ok(muse, "add_group", new { name = groupName });
        var oven = Unique("Oven");
        var card = await Ok(muse, "add_characteristic", new { name = oven, kind = "text", group = groupName });
        Assert.Equal(groupName, S(card, "board"));
        await Accept(manager, card);
        var trait = await Ok(muse, "add_characteristic", new { name = oven, kind = "text", group = groupName });
        Assert.Equal("group", S(trait, "scope"));
        var inGroup = S(await Ok(muse, "add_business", new { name = Unique("Bakery"), group = groupName }), "id");
        var outside = S(await Ok(muse, "add_business", new { name = Unique("Garage") }), "id");
        await Ok(muse, "set_characteristics", new { businessId = inGroup, values = new Dictionary<string, object?> { [oven] = "Wood-fired" }, source = "Instagram photos" });
        Assert.Contains("no such characteristic", await Refused(muse, "set_characteristics", new { businessId = outside, values = new Dictionary<string, object?> { [oven] = "Gas" } }));
        var listed = await Ok(muse, "list_characteristics", new { group = groupName });
        Assert.Contains(listed.GetProperty("characteristics").EnumerateArray(), t => S(t, "name") == oven && t.GetProperty("checked").GetInt32() == 1);

        var own = await Ok(muse, "add_characteristic", new { name = "Has a dog", businessId = outside });
        Assert.Equal("business", S(own, "scope"));
        await Ok(muse, "set_characteristics", new { businessId = outside, values = new Dictionary<string, object?> { ["has a dog"] = "yes" }, sources = new Dictionary<string, string> { ["Has a dog"] = "Google reviews" } });

        Assert.Contains("No group", await Refused(muse, "add_characteristic", new { name = "x", group = "Nowhere at all" }));
        Assert.Contains("at least two options", await Refused(muse, "add_characteristic", new { name = "y", kind = "choice" }));

        var reader = await Key(manager, businesses: false);
        Assert.Contains("may not add or change businesses", await Refused(reader, "add_characteristic", new { name = "z" }));
        Assert.Contains("may not add or change businesses", await Refused(reader, "set_characteristics", new { businessId = inGroup, values = new Dictionary<string, object?> { [oven] = "Gas" } }));
        Assert.False((await Call(reader, "list_characteristics")).IsError);
    }

    [Fact]
    public async Task Muse_reads_the_board_proposes_cards_and_argues_and_only_the_person_decides()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var muse = await Key(manager);
        var groupName = Unique("Electricians");
        var groupId = S(await Ok(muse, "add_group", new { name = groupName }), "id");
        var empty = await Ok(muse, "get_brainstorm", new { group = groupName });
        Assert.Equal(groupName, S(empty, "board"));
        Assert.Equal(0, empty.GetProperty("cards").GetArrayLength());
        Assert.Contains("propose_characteristics", S(empty, "note"));
        Assert.Contains(empty.GetProperty("otherBoards").EnumerateArray(), b => S(b, "board") == "All businesses");

        var licence = Unique("Licence");
        await SiteTrait(manager, licence, "yes_no", groupId: Guid.Parse(groupId));
        var emergency = Unique("Emergency calls");
        var solar = Unique("Solar panels");
        var proposed = await Ok(muse, "propose_characteristics", new
        {
            group = groupName,
            cards = new object[]
            {
                new { name = emergency, why = "Works at night → offer a missed-call bot", howToCheck = "Google Maps hours" },
                new { name = solar, kind = "choice", options = new[] { "Installs", "Repairs", "No" }, why = "Solar → a quote form" },
                new { name = "No reason given" },
                new { name = licence, why = "Already a characteristic" },
                new { name = "Size", kind = "choice", options = new[] { "Only one" }, why = "x" },
            },
        });
        Assert.Equal([emergency, solar], proposed.GetProperty("added").EnumerateArray().Select(x => S(x, "name")));
        var skipped = proposed.GetProperty("skipped").EnumerateArray().ToList();
        Assert.Equal(3, skipped.Count);
        Assert.Contains("why", S(skipped[0], "problem"));
        Assert.Contains("already a characteristic", S(skipped[1], "problem"));
        Assert.Contains("at least two options", S(skipped[2], "problem"));
        Assert.Contains("accepts or rejects", S(proposed, "note"));

        // The board shows them, signed by the key, and they do not cover each other
        var board = await Ok(muse, "get_brainstorm", new { group = groupName });
        Assert.Contains(board.GetProperty("characteristics").EnumerateArray(), t => S(t, "name") == licence);
        var cards = board.GetProperty("cards").EnumerateArray().ToList();
        Assert.All(cards, c => Assert.Equal("Muse (AI assistant)", S(c, "proposedBy")));
        var emergencyCard = cards.Single(c => S(c, "name") == emergency);
        var solarCard = cards.Single(c => S(c, "name") == solar);
        Assert.Equal("proposed", S(emergencyCard, "status"));
        var site = JsonDocument.Parse(await (await manager.GetAsync($"/api/trait-ideas/board?groupId={groupId}")).Content.ReadAsStringAsync()).RootElement;
        var placed = site.GetProperty("ideas").EnumerateArray().ToList();
        Assert.All(placed, i => Assert.True(i.GetProperty("byAssistant").GetBoolean()));
        Assert.NotEqual((placed[0].GetProperty("x").GetInt32(), placed[0].GetProperty("y").GetInt32()),
                        (placed[1].GetProperty("x").GetInt32(), placed[1].GetProperty("y").GetInt32()));

        // An argument moves the card to discussing
        var argued = await Ok(muse, "add_card_argument", new { cardId = S(emergencyCard, "id"), stance = "against", text = "Hard to check from outside" });
        Assert.Equal("discussing", S(argued, "status"));
        Assert.Contains("stance", await Refused(muse, "add_card_argument", new { cardId = S(emergencyCard, "id"), stance = "maybe", text = "x" }));
        Assert.Contains("No card", await Refused(muse, "add_card_argument", new { cardId = Guid.NewGuid().ToString(), text = "x" }));
        var withArgument = (await Ok(muse, "get_brainstorm", new { group = groupName })).GetProperty("cards").EnumerateArray().Single(c => S(c, "name") == emergency);
        var argument = withArgument.GetProperty("arguments")[0];
        Assert.Equal("against", S(argument, "stance"));
        Assert.Equal("Muse (AI assistant)", S(argument, "by"));

        // The person rejects one: proposing it again is refused with the reason
        var rejected = await manager.PostJson($"/api/trait-ideas/{S(solarCard, "id")}/reject", new { reason = "Too few of them do solar" });
        Assert.True(rejected.IsSuccessStatusCode);
        var again = await Ok(muse, "propose_characteristics", new { group = groupName, cards = new[] { new { name = solar.ToUpper(), why = "again" } } });
        Assert.Contains("Too few of them do solar", S(again.GetProperty("skipped")[0], "problem"));
        var viaAdd = await Ok(muse, "add_characteristic", new { name = solar, group = groupName });
        Assert.Equal("rejected", S(viaAdd, "status"));
        Assert.Contains("Too few of them do solar", S(viaAdd, "note"));

        // The person accepts the other one: now it is the group's characteristic
        var accept = await manager.PostAsync($"/api/trait-ideas/{S(emergencyCard, "id")}/accept", null);
        Assert.True(accept.IsSuccessStatusCode);
        var business = S(await Ok(muse, "add_business", new { name = Unique("Electrician"), group = groupName }), "id");
        await Ok(muse, "set_characteristics", new { businessId = business, values = new Dictionary<string, object?> { [emergency] = "yes" }, source = "Google Maps: open 24 hours" });
        var decided = (await Ok(muse, "get_brainstorm", new { group = groupName })).GetProperty("cards").EnumerateArray().ToList();
        Assert.Equal("accepted", S(decided.Single(c => S(c, "name") == emergency), "status"));
        Assert.Equal("Too few of them do solar", S(decided.Single(c => S(c, "name") == solar), "reason"));

        Assert.Contains("No group", await Refused(muse, "get_brainstorm", new { group = "Nowhere at all" }));
        Assert.Contains("Up to 6", await Refused(muse, "propose_characteristics", new { cards = Enumerable.Range(0, 7).Select(i => new { name = $"c{i}", why = "x" }) }));
        var reader = await Key(manager, businesses: false);
        Assert.Contains("may not add or change businesses", await Refused(reader, "propose_characteristics", new { cards = new[] { new { name = "z", why = "x" } } }));
        Assert.False((await Call(reader, "get_brainstorm")).IsError);

        var actions = await (await manager.GetAsync("/api/tokens/actions?limit=200")).Read<List<JsonElement>>();
        Assert.Contains(actions, x => x.GetProperty("tool").GetString() == "propose_characteristics" && x.GetProperty("objectId").GetString() == S(emergencyCard, "id"));
        Assert.Contains(actions, x => x.GetProperty("tool").GetString() == "add_card_argument");
    }

    [Fact]
    public async Task Muse_checks_from_the_queue_says_where_it_saw_each_value_and_the_person_confirms_or_overrides()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var muse = await Key(manager);
        var groupName = Unique("Plumbers");
        var groupId = Guid.Parse(S(await Ok(muse, "add_group", new { name = groupName }), "id"));

        // An accepted card: its "why" and "how to check" come with the queue
        var hours = Unique("Night hours");
        var card = await Ok(muse, "add_characteristic", new { name = hours, group = groupName, why = "Night work → a missed-call bot", howToCheck = "Google Maps hours" });
        await Accept(manager, card);
        var vans = Unique("Vans");
        await SiteTrait(manager, vans, "number", groupId: groupId);
        var city = Unique("Town");
        var a = S(await Ok(muse, "add_business", new { name = "A " + Unique("Plumber"), group = groupName, city, website = "https://a.example" }), "id");
        var b = S(await Ok(muse, "add_business", new { name = "B " + Unique("Plumber"), group = groupName, city }), "id");
        var away = S(await Ok(muse, "add_business", new { name = "C " + Unique("Plumber"), group = groupName, city }), "id");
        await Ok(muse, "update_business", new { id = away, doNotContact = true, doNotContactReason = "Asked not to" });

        var queue = await Ok(muse, "get_check_queue", new { group = groupName });
        Assert.Equal(2, queue.GetProperty("remaining").GetInt32());
        var hoursRow = queue.GetProperty("characteristics").EnumerateArray().Single(t => S(t, "name") == hours);
        Assert.Equal("Google Maps hours", S(hoursRow, "howToCheck"));
        Assert.Equal("Night work → a missed-call bot", S(hoursRow, "why"));
        Assert.Equal(2, hoursRow.GetProperty("notChecked").GetInt32());
        var listed = queue.GetProperty("businesses").EnumerateArray().ToList();
        Assert.DoesNotContain(listed, x => S(x, "id") == away);
        Assert.Equal("https://a.example", S(listed.Single(x => S(x, "id") == a), "website"));
        Assert.All(listed, x => Assert.Contains(vans, x.GetProperty("notChecked").EnumerateArray().Select(n => n.GetString())));

        // A value needs a source; with one it is the assistant's until the person confirms it
        Assert.Contains("say where you saw it", await Refused(muse, "set_characteristics", new { businessId = a, values = new Dictionary<string, object?> { [hours] = "yes" } }));
        await Ok(muse, "set_characteristics", new { businessId = a, values = new Dictionary<string, object?> { [hours] = "yes", [vans] = 3 },
            source = "Google Maps", sources = new Dictionary<string, string> { [vans] = "Photos on the website" } });
        var marked = await (await manager.GetAsync($"/api/prospects/{a}/traits")).Read<List<BusinessTrait>>();
        Assert.Equal("Google Maps", marked.Single(t => t.Name == hours).Source);
        Assert.Equal("Photos on the website", marked.Single(t => t.Name == vans).Source);
        Assert.All(marked.Where(t => t.Name == hours || t.Name == vans), t => Assert.True(t.ByAssistant));
        var seen = (await Ok(muse, "get_business", new { id = a })).GetProperty("characteristics").EnumerateArray().Single(t => S(t, "name") == hours);
        Assert.False(seen.GetProperty("confirmedByUser").GetBoolean());

        // Only b is left, with one characteristic
        var after = await Ok(muse, "get_check_queue", new { group = groupName, characteristic = hours.ToLower() });
        Assert.Equal([b], after.GetProperty("businesses").EnumerateArray().Select(x => S(x, "id")));
        Assert.Contains("No characteristic", await Refused(muse, "get_check_queue", new { group = groupName, characteristic = "Nothing like it" }));

        // The person confirms one (the same value) and overrides the other: the assistant keeps away from both
        var hoursId = marked.Single(t => t.Name == hours).TraitId;
        var vansId = marked.Single(t => t.Name == vans).TraitId;
        Assert.True((await manager.PutAsJsonAsync($"/api/prospects/{a}/traits/{hoursId}", new { value = "yes" })).IsSuccessStatusCode);
        Assert.True((await manager.PutAsJsonAsync($"/api/prospects/{a}/traits/{vansId}", new { value = "5" })).IsSuccessStatusCode);
        var mine = await (await manager.GetAsync($"/api/prospects/{a}/traits")).Read<List<BusinessTrait>>();
        Assert.All(mine.Where(t => t.Name == hours || t.Name == vans), t => { Assert.False(t.ByAssistant); Assert.Null(t.Source); Assert.NotEqual("Muse (AI assistant)", t.UpdatedBy); });
        var again = await Ok(muse, "set_characteristics", new { businessId = a, values = new Dictionary<string, object?> { [vans] = 2, [hours] = null }, source = "Facebook" });
        Assert.Equal(2, again.GetProperty("keptByUser").GetArrayLength());
        Assert.Contains("tell him", S(again, "note"));
        Assert.Equal(0, again.GetProperty("changes").GetArrayLength());
        var still = await (await manager.GetAsync($"/api/prospects/{a}/traits")).Read<List<BusinessTrait>>();
        Assert.Equal("5", still.Single(t => t.Name == vans).Value);
        Assert.Equal("yes", still.Single(t => t.Name == hours).Value);
    }
}
