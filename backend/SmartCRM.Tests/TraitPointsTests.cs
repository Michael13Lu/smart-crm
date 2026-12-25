using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace SmartCRM.Tests;

/// <summary>Points for characteristics: the system counts the need of a business and its score; a model never types them in.</summary>
public class TraitPointsTests(CrmApp app) : IClassFixture<CrmApp>
{
    private record Id1(Guid Id);
    private record Trait(Guid Id, int Weight, List<string> PointsFor);
    private record BusinessTrait(Guid TraitId, string Name, string? Value, int Weight, int? Points);
    private record Points(int? Need, int Value, int Reach, int Earned, int Possible, int Checked, int Total);
    private record Business(Guid Id, string Name, Guid? GroupId, int? Score, int? ScoreNeed, Points? Points);
    private record Idea(Guid Id, int Weight, List<string> PointsFor, Guid? TraitId);
    private record Part(int? Value, List<string> Reasons);
    private record Suggestion(int? Score, Part Need, Part Value, Part Reach);
    private record CreatedToken(string Token);

    private static string Unique(string s) => $"{s} {Guid.NewGuid():N}"[..(s.Length + 9)];

    private static async Task<T> Good<T>(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        return await res.Read<T>();
    }

    private static async Task<string> Bad(HttpResponseMessage res)
    {
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        return JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement.GetProperty("message").GetString()!;
    }

    private static async Task<Guid> Group(HttpClient c, int? typicalValue = 50) =>
        (await Good<Id1>(await c.PostJson("/api/prospect-groups", new { name = Unique("Group"), isActive = true, needsBooking = false, typicalValue }))).Id;

    private static async Task<Trait> NewTrait(HttpClient c, string name, Guid group, int weight, params string[] pointsFor) =>
        await Good<Trait>(await c.PostJson("/api/prospect-traits", new { name, kind = "yes_no", groupId = group, weight, pointsFor }));

    private static async Task<Business> NewBusiness(HttpClient c, Guid group, int? score = null) =>
        await Good<Business>(await c.PostJson("/api/prospects", new { name = Unique("Business"), groupId = group, score, phone = "05" + Random.Shared.Next(10000000, 99999999) }));

    private static async Task Set(HttpClient c, Guid business, Guid trait, string? value) =>
        await Good<List<BusinessTrait>>(await c.PutJson($"/api/prospects/{business}/traits/{trait}", new { value }));

    private static async Task<Business> Get(HttpClient c, Guid id) => await Good<Business>(await c.GetAsync($"/api/prospects/{id}"));

    // Group value 50 and unknown reviews = 50; a mobile number = 20 + 40
    private const int Value = 50, Reach = 60;
    private static int Total(int need) => (int)Math.Round((need * 50 + Value * 30 + Reach * 20) / 100.0, MidpointRounding.AwayFromZero);

    [Fact]
    public async Task What_is_missing_gives_points_and_not_checked_gives_none()
    {
        var c = await app.ClientFor(CrmApp.Manager);
        var group = await Group(c);
        var site = await NewTrait(c, "Website", group, 30, "no");
        var form = await NewTrait(c, "Online request", group, 25, "NO");
        Assert.Equal(["no"], form.PointsFor);
        var whatsApp = await NewTrait(c, "WhatsApp", group, 15, "no");
        var reviews = await NewTrait(c, "Answers reviews", group, 10, "no");
        await NewTrait(c, "Parking", group, 0);
        var vanya = await NewBusiness(c, group);

        // Nothing checked: the need is unknown, not zero
        Assert.Null(vanya.Points!.Need);
        Assert.Null(vanya.Score);
        Assert.Equal((0, 80, 0, 4), (vanya.Points.Earned, vanya.Points.Possible, vanya.Points.Checked, vanya.Points.Total));

        await Set(c, vanya.Id, site.Id, "no");
        await Set(c, vanya.Id, form.Id, "no");
        await Set(c, vanya.Id, whatsApp.Id, "yes");
        var some = await Get(c, vanya.Id);
        Assert.Equal((55, 3, 4), (some.Points!.Earned, some.Points.Checked, some.Points.Total));
        await Set(c, vanya.Id, reviews.Id, "no");
        var all = await Get(c, vanya.Id);
        Assert.Equal((65, 81), (all.Points!.Earned, all.Points.Need!.Value));
        Assert.Equal((Value, Reach), (all.Points.Value, all.Points.Reach));
        Assert.Equal(Total(81), all.Score);

        // Has everything: checked, and no need
        var dani = await NewBusiness(c, group);
        foreach (var t in new[] { site, form, whatsApp, reviews }) await Set(c, dani.Id, t.Id, "yes");
        var none = await Get(c, dani.Id);
        Assert.Equal((0, Total(0)), (none.Points!.Need!.Value, none.Score!.Value));

        // The list puts who needs more first, and the suggestion explains it
        var list = (await Good<List<Business>>(await c.GetAsync($"/api/prospects?groupId={group}"))).Select(b => b.Id).ToList();
        Assert.Equal([vanya.Id, dani.Id], list);
        var why = await Good<Suggestion>(await c.GetAsync($"/api/prospects/{vanya.Id}/score-suggestion"));
        Assert.Equal((81, Total(81)), (why.Need.Value!.Value, why.Score!.Value));
        Assert.Contains("Website: no (+30)", why.Need.Reasons);

        // Taking an answer back takes its points back
        await Set(c, vanya.Id, site.Id, null);
        Assert.Equal((35, 3), ((await Get(c, vanya.Id)).Points!.Earned, (await Get(c, vanya.Id)).Points!.Checked));
    }

    [Fact]
    public async Task The_score_follows_the_points_and_the_one_set_by_hand_comes_back()
    {
        var c = await app.ClientFor(CrmApp.Manager);
        var group = await Group(c);
        var site = await NewTrait(c, "Website", group, 0);
        var b = await NewBusiness(c, group, score: 70);
        await Set(c, b.Id, site.Id, "no");
        Assert.Equal(70, (await Get(c, b.Id)).Score);

        // Points given later count for what is already checked
        await Good<Trait>(await c.PutJson($"/api/prospect-traits/{site.Id}", new { name = "Website", kind = "yes_no", groupId = group, weight = 30, pointsFor = new[] { "no" } }));
        Assert.Equal(Total(100), (await Get(c, b.Id)).Score);
        // Another characteristic: more points are possible now
        var form = await NewTrait(c, "Form", group, 30, "no");
        Assert.Equal(50, (await Get(c, b.Id)).Points!.Need);

        // Editing the card sends the counted score back: it is not taken for one set by hand
        var now = await Get(c, b.Id);
        await Good<Business>(await c.PutJson($"/api/prospects/{b.Id}", new { name = b.Name, groupId = group, score = now.Score, phone = "0501234567", scoreValue = 100 }));
        Assert.Equal((int)Math.Round((50 * 50 + 100 * 30 + Reach * 20) / 100.0, MidpointRounding.AwayFromZero), (await Get(c, b.Id)).Score);

        // A rename without points keeps them
        var renamed = await Good<Trait>(await c.PutJson($"/api/prospect-traits/{site.Id}", new { name = "Has a site", kind = "yes_no", groupId = group }));
        Assert.Equal(30, renamed.Weight);

        // Another group has other characteristics; back again, the points are back
        var other = await Group(c);
        await Good<Business>(await c.PutJson($"/api/prospects/{b.Id}", new { name = b.Name, groupId = other, score = 1, phone = "0501234567" }));
        Assert.Equal(70, (await Get(c, b.Id)).Score);
        Assert.Null((await Get(c, b.Id)).Points);
        await Good<Business>(await c.PutJson($"/api/prospects/{b.Id}", new { name = b.Name, groupId = group, score = 70, phone = "0501234567" }));
        Assert.Equal(Total(50), (await Get(c, b.Id)).Score);

        await c.DeleteAsync($"/api/prospect-traits/{site.Id}");
        await c.DeleteAsync($"/api/prospect-traits/{form.Id}");
        Assert.Equal(70, (await Get(c, b.Id)).Score);
    }

    [Fact]
    public async Task The_kind_of_business_changes_the_score_and_a_deleted_group_gives_it_back()
    {
        var c = await app.ClientFor(CrmApp.Manager);
        var group = await Group(c, typicalValue: 50);
        var site = await NewTrait(c, "Website", group, 30, "no");
        var b = await NewBusiness(c, group, score: 33);
        await Set(c, b.Id, site.Id, "no");
        Assert.Equal(Total(100), (await Get(c, b.Id)).Score);
        await Good<Id1>(await c.PutJson($"/api/prospect-groups/{group}", new { name = Unique("Group"), isActive = true, needsBooking = false, typicalValue = 90 }));
        Assert.Equal((90, Total(100) + 12), ((await Get(c, b.Id)).Points!.Value, (await Get(c, b.Id)).Score!.Value));
        await c.DeleteAsync($"/api/prospect-groups/{group}");
        Assert.Equal(33, (await Get(c, b.Id)).Score);
    }

    [Fact]
    public async Task Points_that_say_nothing_are_refused()
    {
        var c = await app.ClientFor(CrmApp.Manager);
        var group = await Group(c);
        Task<HttpResponseMessage> Add(object body) => c.PostJson("/api/prospect-traits", body);
        Assert.Contains("which answer", await Bad(await Add(new { name = "A", kind = "yes_no", groupId = group, weight = 10 })));
        Assert.Contains("every answer", await Bad(await Add(new { name = "A", kind = "yes_no", groupId = group, weight = 10, pointsFor = new[] { "yes", "no" } })));
        Assert.Contains("between 0 and 100", await Bad(await Add(new { name = "A", kind = "yes_no", groupId = group, weight = 101, pointsFor = new[] { "no" } })));
        Assert.Contains("yes/no and a choice", await Bad(await Add(new { name = "A", kind = "number", groupId = group, weight = 10, pointsFor = new[] { "1" } })));
        Assert.Contains("not one of the answers", await Bad(await Add(new { name = "A", kind = "choice", options = new[] { "Old", "New" }, groupId = group, weight = 10, pointsFor = new[] { "None" } })));
        var ok = await Good<Trait>(await Add(new { name = "Site", kind = "choice", options = new[] { "None", "Old", "New" }, groupId = group, weight = 40, pointsFor = new[] { "old", "None" } }));
        Assert.Equal(["None", "Old"], ok.PointsFor);
        // An option that gives points cannot vanish unnoticed
        Assert.Contains("not one of the answers", await Bad(await c.PutJson($"/api/prospect-traits/{ok.Id}", new { name = "Site", kind = "choice", options = new[] { "None", "New" }, groupId = group })));
    }

    [Fact]
    public async Task A_card_carries_its_points_into_the_characteristic()
    {
        var c = await app.ClientFor(CrmApp.Manager);
        var group = await Group(c);
        var card = await Good<Idea>(await c.PostJson("/api/trait-ideas", new { name = "Website", kind = "yes_no", groupId = group, weight = 30, pointsFor = new[] { "no" } }));
        Assert.Equal(30, card.Weight);
        card = await Good<Idea>(await c.PutJson($"/api/trait-ideas/{card.Id}", new { name = "Website", kind = "yes_no", weight = 40, pointsFor = new[] { "no" } }));
        card = await Good<Idea>(await c.PostJson($"/api/trait-ideas/{card.Id}/accept", new { }));
        var trait = (await Good<List<Trait>>(await c.GetAsync("/api/prospect-traits"))).Single(t => t.Id == card.TraitId);
        Assert.Equal(40, trait.Weight);
        Assert.Equal(["no"], trait.PointsFor);
    }

    [Fact]
    public async Task A_model_suggests_points_and_marks_answers_but_never_sets_a_counted_score()
    {
        var c = await app.ClientFor(CrmApp.Manager);
        var groupName = Unique("Group");
        var group = (await Good<Id1>(await c.PostJson("/api/prospect-groups", new { name = groupName, isActive = true, needsBooking = false, typicalValue = 50 }))).Id;
        var token = await c.PostJson("/api/tokens", new { name = "Muse", rights = new { notes = false, businesses = true, tasks = false } });
        var muse = app.CreateClient();
        muse.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await token.Read<CreatedToken>()).Token);

        var put = await Ok(muse, "propose_characteristics", new { group = groupName, cards = new object[]
        {
            new { name = "Website", why = "No site → offer one", weight = 30, pointsFor = new[] { "no" } },
            new { name = "Form", why = "No form", weight = 10 },
        } });
        Assert.Equal(1, put.GetProperty("added").GetArrayLength());
        Assert.Contains("which answer", put.GetProperty("skipped")[0].GetProperty("problem").GetString());
        // Until the user accepts it nothing is counted
        var early = await Ok(muse, "add_business", new { name = Unique("Early"), group = groupName, score = 80 });
        Assert.Equal(80, (await Get(c, early.GetProperty("id").GetGuid())).Score);

        await Good<Idea>(await c.PostJson($"/api/trait-ideas/{put.GetProperty("added")[0].GetProperty("id").GetString()}/accept", new { }));
        var added = await Ok(muse, "add_business", new { name = Unique("Later"), group = groupName, score = 80 });
        Assert.True(added.TryGetProperty("scoreIgnored", out _));
        var id = added.GetProperty("id").GetGuid();
        Assert.Null((await Get(c, id)).Score);
        Assert.Contains("counted from its characteristics", await Refused(muse, "update_business", new { id, score = 90 }));
        Assert.Contains("user's decision", await Refused(muse, "add_characteristic", new { name = "Mine", businessId = id, weight = 100, pointsFor = new[] { "yes" } }));

        var marked = await Ok(muse, "set_characteristics", new { businessId = id, values = new { Website = "no" }, source = "Google Maps" });
        Assert.Equal(100, marked.GetProperty("points").GetProperty("need").GetInt32());
        var score = (await Get(c, id)).Score;
        Assert.Equal(score, marked.GetProperty("score").GetInt32());
        var card = await Ok(muse, "get_business", new { id });
        Assert.Equal(100, card.GetProperty("scoreNeed").GetInt32());
        var listed = await Ok(muse, "list_characteristics", new { group = groupName });
        Assert.Contains(listed.GetProperty("characteristics").EnumerateArray(), t => t.TryGetProperty("weight", out var w) && w.GetInt32() == 30);
    }

    private static async Task<(string Text, bool IsError)> Call(HttpClient c, string tool, object arguments)
    {
        var message = JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name = tool, arguments } });
        var res = await c.PostAsync("/mcp", new StringContent(message, Encoding.UTF8, "application/json"));
        var result = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement.GetProperty("result");
        return (result.GetProperty("content")[0].GetProperty("text").GetString()!, result.GetProperty("isError").GetBoolean());
    }

    private static async Task<JsonElement> Ok(HttpClient c, string tool, object arguments)
    {
        var (text, failed) = await Call(c, tool, arguments);
        Assert.False(failed, text);
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    private static async Task<string> Refused(HttpClient c, string tool, object arguments)
    {
        var (text, failed) = await Call(c, tool, arguments);
        Assert.True(failed, text);
        return text;
    }
}
