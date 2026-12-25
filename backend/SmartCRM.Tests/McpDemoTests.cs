using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace SmartCRM.Tests;

/// <summary>The MCP tools for demos: an assistant prepares a hidden page, the user publishes it.</summary>
public class McpDemoTests(CrmApp app) : IClassFixture<CrmApp>
{
    private record CreatedToken(string Token);
    private record DemoView(Guid Id, Guid? GroupId, string Title, string Slug, bool IsPublished, JsonElement Content);

    private async Task<HttpClient> Key(HttpClient owner, bool businesses)
    {
        var res = await owner.PostJson("/api/tokens", new { name = "Muse", rights = new { notes = false, businesses, tasks = false } });
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await res.Read<CreatedToken>()).Token);
        return client;
    }

    private static async Task<(string Text, bool IsError)> Call(HttpClient c, string tool, object arguments)
    {
        var message = JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name = tool, arguments } });
        var res = await c.PostAsync("/mcp", new StringContent(message, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var result = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement.GetProperty("result");
        return (result.GetProperty("content")[0].GetProperty("text").GetString()!, result.GetProperty("isError").GetBoolean());
    }

    private static async Task<JsonElement> Ok(HttpClient c, string tool, object arguments)
    {
        var (text, failed) = await Call(c, tool, arguments);
        Assert.False(failed, text);
        return JsonDocument.Parse(text).RootElement;
    }

    private static async Task<string> Fails(HttpClient c, string tool, object arguments)
    {
        var (text, failed) = await Call(c, tool, arguments);
        Assert.True(failed, text);
        return text;
    }

    [Fact]
    public async Task An_assistant_prepares_a_hidden_demo_and_cannot_touch_a_published_one()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var muse = await Key(manager, businesses: true);
        var group = $"Electricians {Guid.NewGuid():N}";
        await Ok(muse, "add_group", new { name = group });

        var made = await Ok(muse, "save_demo", new
        {
            group, title = "Example", businessName = "חשמל לדוגמה", headline = "חשמלאי", accent = "amber", icon = "bolt",
            services = new[] { new { title = "לוחות", text = "החלפה" } }, posts = new[] { new { label = "טיפ", text = "בדקו", art = "tip" } }, steps = new[] { "שולחים תמונה" },
        });
        var id = made.GetProperty("id").GetString()!;
        var slug = made.GetProperty("slug").GetString()!;
        Assert.False(made.GetProperty("published").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await app.CreateClient().GetAsync($"/api/demos/public/{slug}")).StatusCode);

        // Only what is given changes
        await Ok(muse, "save_demo", new { id, headline = "חשמלאי שמגיע בזמן" });
        var content = (await Ok(muse, "get_demo", new { id })).GetProperty("content");
        Assert.Equal("חשמלאי שמגיע בזמן", content.GetProperty("headline").GetString());
        Assert.Equal("חשמל לדוגמה", content.GetProperty("businessName").GetString());
        Assert.Equal(1, content.GetProperty("services").GetArrayLength());

        // The user publishes it on the site: from here it is no longer changed, only copied
        var demo = (await (await manager.GetAsync("/api/demos")).Read<List<DemoView>>()).Single(d => d.Id == Guid.Parse(id));
        var published = await manager.PutJson($"/api/demos/{id}", new { demo.GroupId, demo.Title, demo.Slug, isPublished = true, demo.Content });
        Assert.True(published.IsSuccessStatusCode, await published.Content.ReadAsStringAsync());
        Assert.Contains("published", await Fails(muse, "save_demo", new { id, headline = "x" }));

        var copy = await Ok(muse, "save_demo", new { copyFrom = id, title = "Copy", group = "any" });
        Assert.NotEqual(slug, copy.GetProperty("slug").GetString());
        var listed = (await Ok(muse, "list_demos", new { group })).GetProperty("demos").EnumerateArray().ToList();
        Assert.True(listed.Single(d => d.GetProperty("id").GetString() == id).GetProperty("published").GetBoolean());
        Assert.Equal("any", listed.Single(d => d.GetProperty("title").GetString() == "Copy").GetProperty("group").GetString());
    }

    [Fact]
    public async Task Wrong_values_and_missing_rights_are_explained()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var muse = await Key(manager, businesses: true);
        Assert.Contains("name for the demo", await Fails(muse, "save_demo", new { businessName = "A", headline = "B" }));
        Assert.Contains("headline", await Fails(muse, "save_demo", new { title = "T", businessName = "A" }));
        Assert.Contains("Color", await Fails(muse, "save_demo", new { title = "T", businessName = "A", headline = "B", accent = "red" }));
        Assert.Contains("posts", await Fails(muse, "save_demo", new { title = "T", businessName = "A", headline = "B", posts = "x" }));
        Assert.Contains("No demo", await Fails(muse, "get_demo", new { id = Guid.NewGuid() }));
        Assert.Contains("may not", await Fails(await Key(manager, businesses: false), "save_demo", new { title = "T" }));
        Assert.Contains("role", await Fails(await Key(await app.ClientFor(CrmApp.Viewer), businesses: true), "save_demo", new { title = "T" }));
    }
}
