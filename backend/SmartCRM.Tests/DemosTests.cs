using System.Net;

namespace SmartCRM.Tests;

/// <summary>Example pages per group: managed by the user, read by anyone with the link while published.</summary>
public class DemosTests(CrmApp app) : IClassFixture<CrmApp>
{
    private record Id1(Guid Id);
    private record Service(string Title, string Text);
    private record Content(string Language, string BusinessName, List<Service> Services);
    private record Demo(Guid Id, Guid? GroupId, string? GroupName, string Title, string Slug, bool IsPublished, Content Content);

    private static object Body(string? slug = null, Guid? groupId = null, bool isPublished = true, string accent = "amber", string art = "tip", string name = "חשמל לדוגמה") => new
    {
        groupId, title = "Electrician", slug, isPublished,
        content = new
        {
            language = "he", accent, icon = "bolt", businessName = $" {name} ", headline = "חשמלאי שמגיע בזמן", about = "", phone = "050-000-0000", area = "חולון",
            services = new[] { new { title = "לוחות חשמל", text = "" }, new { title = "  ", text = "dropped" } },
            posts = new[] { new { label = "טיפ", text = "בדקו את מפסק הפחת", art } },
            steps = new[] { "שולחים תמונה", "" },
        },
    };

    private static string Slug() => $"t-{Guid.NewGuid():N}"[..14];

    private static async Task<Demo> Good(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        return await res.Read<Demo>();
    }

    [Fact]
    public async Task A_visitor_opens_a_published_demo_and_never_a_hidden_one()
    {
        var c = await app.ClientFor(CrmApp.Manager);
        var visitor = app.CreateClient();
        var slug = Slug();
        var demo = await Good(await c.PostJson("/api/demos", Body(slug)));
        Assert.Equal("חשמל לדוגמה", demo.Content.BusinessName);
        Assert.Single(demo.Content.Services);

        var res = await visitor.GetAsync($"/api/demos/public/{slug}");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var text = await res.Content.ReadAsStringAsync();
        Assert.DoesNotContain("groupId", text); // only what the page shows
        Assert.DoesNotContain("Electrician", text);

        await Good(await c.PutJson($"/api/demos/{demo.Id}", Body(slug, isPublished: false)));
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync($"/api/demos/public/{slug}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.GetAsync("/api/demos")).StatusCode);
    }

    [Fact]
    public async Task Only_a_manager_changes_demos()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var viewer = await app.ClientFor(CrmApp.Viewer);
        var demo = await Good(await manager.PostJson("/api/demos", Body(Slug())));
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostJson("/api/demos", Body())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PutJson($"/api/demos/{demo.Id}", Body())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.DeleteAsync($"/api/demos/{demo.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync("/api/demos")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await manager.DeleteAsync($"/api/demos/{demo.Id}")).StatusCode);
    }

    [Fact]
    public async Task The_address_is_checked_unique_and_made_when_empty()
    {
        var c = await app.ClientFor(CrmApp.Manager);
        var slug = Slug();
        var first = await Good(await c.PostJson("/api/demos", Body(slug.ToUpperInvariant())));
        Assert.Equal(slug, first.Slug);
        foreach (var bad in new[] { slug, "חשמל", "a b", "-ab", "ab", "a/../b" })
            Assert.Equal(HttpStatusCode.BadRequest, (await c.PostJson("/api/demos", Body(bad))).StatusCode);
        var made = await Good(await c.PostJson("/api/demos", Body()));
        Assert.StartsWith("demo-", made.Slug);
        Assert.Equal(slug, (await Good(await c.PutJson($"/api/demos/{first.Id}", Body()))).Slug); // left empty: stays
    }

    [Fact]
    public async Task What_the_page_cannot_show_is_refused()
    {
        var c = await app.ClientFor(CrmApp.Manager);
        foreach (var bad in new[] { Body(accent: "red;}"), Body(art: "x"), Body(name: ""), Body(name: new string('a', 101)), Body(groupId: Guid.NewGuid()) })
            Assert.Equal(HttpStatusCode.BadRequest, (await c.PostJson("/api/demos", bad)).StatusCode);
    }

    [Fact]
    public async Task A_group_shows_its_demos_and_leaves_them_when_deleted()
    {
        var c = await app.ClientFor(CrmApp.Manager);
        async Task<Guid> Group() => (await (await c.PostJson("/api/prospect-groups", new { name = $"G {Guid.NewGuid():N}", isActive = true, needsBooking = false })).Read<Id1>()).Id;
        var (mine, other) = (await Group(), await Group());
        var a = await Good(await c.PostJson("/api/demos", Body(groupId: mine)));
        var b = await Good(await c.PostJson("/api/demos", Body(groupId: other)));
        Assert.NotNull(a.GroupName);

        var shown = await (await c.GetAsync($"/api/demos?groupId={mine}")).Read<List<Demo>>();
        Assert.Contains(shown, d => d.Id == a.Id);
        Assert.DoesNotContain(shown, d => d.Id == b.Id);

        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/prospect-groups/{mine}")).StatusCode);
        var left = (await (await c.GetAsync("/api/demos")).Read<List<Demo>>()).Single(d => d.Id == a.Id);
        Assert.Null(left.GroupId);
    }
}
