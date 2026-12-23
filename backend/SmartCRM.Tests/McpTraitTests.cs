using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace SmartCRM.Tests;

/// <summary>The MCP tools for characteristics: list, add, mark a business, and search by them.</summary>
public class McpTraitTests(CrmApp app) : IClassFixture<CrmApp>
{
    private record CreatedToken(string Token);
    private record BusinessTrait(Guid TraitId, string Name, string? Value, string? UpdatedBy);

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
    private static List<string> Ids(JsonElement search) => search.GetProperty("businesses").EnumerateArray().Select(b => S(b, "id")).ToList();

    [Fact]
    public async Task Muse_defines_characteristics_marks_businesses_and_finds_who_is_not_checked()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var muse = await Key(manager);
        var parkingName = Unique("Parking");
        var parking = await Ok(muse, "add_characteristic", new { name = parkingName });
        Assert.True(parking.GetProperty("created").GetBoolean());
        Assert.Equal("yes_no", S(parking, "kind"));
        var again = await Ok(muse, "add_characteristic", new { name = parkingName.ToLower() });
        Assert.True(again.GetProperty("alreadyExists").GetBoolean());
        Assert.Equal(S(parking, "id"), S(again, "id"));
        var styleName = Unique("Style");
        await Ok(muse, "add_characteristic", new { name = styleName, kind = "choice", options = new[] { "Modern", "Classic" } });
        var staffName = Unique("Staff");
        await Ok(muse, "add_characteristic", new { name = staffName, kind = "number" });

        var listed = await Ok(muse, "list_characteristics", new { });
        Assert.Contains(listed.GetProperty("characteristics").EnumerateArray(), t => S(t, "name") == styleName && t.GetProperty("options").GetArrayLength() == 2);

        var city = Unique("Town");
        var a = S(await Ok(muse, "add_business", new { name = Unique("Salon A"), city }), "id");
        var b = S(await Ok(muse, "add_business", new { name = Unique("Salon B"), city }), "id");

        var set = await Ok(muse, "set_characteristics", new { businessId = a, values = new Dictionary<string, object?> { [parkingName] = true, [styleName] = "classic", [staffName] = 4 } });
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

        // null makes it not checked again
        var cleared = await Ok(muse, "set_characteristics", new { businessId = a, values = new Dictionary<string, object?> { [parkingName] = null } });
        Assert.Contains(parkingName, cleared.GetProperty("notChecked").EnumerateArray().Select(x => x.GetString()));

        var actions = await (await manager.GetAsync("/api/tokens/actions?limit=200")).Read<List<JsonElement>>();
        Assert.Contains(actions, x => x.GetProperty("tool").GetString() == "set_characteristics" && x.GetProperty("objectId").GetString() == a);
        Assert.Contains(actions, x => x.GetProperty("tool").GetString() == "add_characteristic");
    }

    [Fact]
    public async Task Group_and_one_business_characteristics_and_keys_without_the_right()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var muse = await Key(manager);
        var groupName = Unique("Bakeries");
        await Ok(muse, "add_group", new { name = groupName });
        var oven = Unique("Oven");
        var trait = await Ok(muse, "add_characteristic", new { name = oven, kind = "text", group = groupName });
        Assert.Equal("group", S(trait, "scope"));
        var inGroup = S(await Ok(muse, "add_business", new { name = Unique("Bakery"), group = groupName }), "id");
        var outside = S(await Ok(muse, "add_business", new { name = Unique("Garage") }), "id");
        await Ok(muse, "set_characteristics", new { businessId = inGroup, values = new Dictionary<string, object?> { [oven] = "Wood-fired" } });
        Assert.Contains("no such characteristic", await Refused(muse, "set_characteristics", new { businessId = outside, values = new Dictionary<string, object?> { [oven] = "Gas" } }));
        var listed = await Ok(muse, "list_characteristics", new { group = groupName });
        Assert.Contains(listed.GetProperty("characteristics").EnumerateArray(), t => S(t, "name") == oven && t.GetProperty("checked").GetInt32() == 1);

        var own = await Ok(muse, "add_characteristic", new { name = "Has a dog", businessId = outside });
        Assert.Equal("business", S(own, "scope"));
        await Ok(muse, "set_characteristics", new { businessId = outside, values = new Dictionary<string, object?> { ["has a dog"] = "yes" } });

        Assert.Contains("No group", await Refused(muse, "add_characteristic", new { name = "x", group = "Nowhere at all" }));
        Assert.Contains("at least two options", await Refused(muse, "add_characteristic", new { name = "y", kind = "choice" }));

        var reader = await Key(manager, businesses: false);
        Assert.Contains("may not add or change businesses", await Refused(reader, "add_characteristic", new { name = "z" }));
        Assert.Contains("may not add or change businesses", await Refused(reader, "set_characteristics", new { businessId = inGroup, values = new Dictionary<string, object?> { [oven] = "Gas" } }));
        Assert.False((await Call(reader, "list_characteristics")).IsError);
    }
}
