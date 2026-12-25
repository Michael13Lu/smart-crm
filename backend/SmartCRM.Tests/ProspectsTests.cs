using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartCRM.API.Controllers;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;

namespace SmartCRM.Tests;

public class ProspectsTests(CrmApp app) : IClassFixture<CrmApp>
{
    private record Message(string Language, string Kind, string Text);
    private record Stats(Dictionary<string, int> ByStatus, Dictionary<string, int> ByGroup, int FollowUpsDue, int Total);
    private record Group(Guid Id, string Name, bool IsActive, bool NeedsBooking, string? OfferHe, string? OfferRu, string? OfferEn, int SortOrder, int ProspectCount);

    private static string Host() => $"biz{Guid.NewGuid():N}"[..14] + ".co.il";
    private static string Phone() => "05" + Random.Shared.Next(10_000_000, 99_999_999);

    private async Task<ProspectDto> Add(HttpClient client, object body)
    {
        var res = await client.PostJson("/api/prospects", body);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return await res.Read<ProspectDto>();
    }

    [Fact]
    public async Task Adding_a_business_checks_its_website()
    {
        var host = Host();
        app.Sites.Sites[host] = """
            <html><head><title>Dental</title></head><body>
            <a href="https://wa.me/972501234567">WhatsApp</a>
            <form><input name="q"></form>
            <footer>© 2015-2019 Dental clinic</footer></body></html>
            """;
        var manager = await app.ClientFor(CrmApp.Manager);
        var p = await Add(manager, new { name = "Smile Dental", groupId = ProspectGroupDefaults.Clinic, city = "ראשון לציון", website = host, phone = Phone() });

        Assert.Equal(ProspectStatus.Researched, p.Status);
        Assert.True(p.SiteReachable);
        Assert.True(p.Https);
        Assert.False(p.MobileFriendly);      // no viewport tag
        Assert.False(p.HasBooking);
        Assert.False(p.HasContactForm);      // a search box is not a contact form
        Assert.True(p.HasWhatsApp);
        Assert.Equal(2019, p.CopyrightYear);
        Assert.Equal([ProspectFinding.NoBooking, ProspectFinding.NotMobile, ProspectFinding.NoContactForm, ProspectFinding.Outdated], p.Findings);
    }

    [Theory]
    [InlineData("""<script>{"45":"wix-seo-bookings-form-index"}</script><p>Electrician</p>""", false)]
    [InlineData("""<!-- booking --><style>.appointment{}</style><p>Electrician</p><script>var a="booking" """, false)]
    [InlineData("""<script>x</script><a href="/booking">Book</a><script>y</script>""", true)]
    [InlineData("""<p>קביעת תור</p>""", true)]
    [InlineData("""<script src="https://assets.calendly.com/widget.js"></script>""", true)]
    public void Online_booking_is_what_a_visitor_sees_or_a_booking_service(string html, bool booking) =>
        Assert.Equal(booking, SiteAuditor.Analyze(new FetchedPage(new Uri("https://example.co.il/"), 200, html)).HasBooking);

    [Fact]
    public async Task A_site_that_does_not_answer_is_noted()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var p = await Add(manager, new { name = "Garage Ofer", groupId = ProspectGroupDefaults.Auto, website = Host() });
        Assert.False(p.SiteReachable);
        Assert.NotNull(p.AuditError);
        Assert.Equal([ProspectFinding.Unreachable], p.Findings);

        // An empty Website field alone is not "no site": nobody has looked yet.
        var notLooked = await Add(manager, new { name = "Studio Lior", groupId = ProspectGroupDefaults.Beauty, phone = Phone() });
        Assert.Equal(ProspectStatus.Found, notLooked.Status);
        Assert.Equal(WebsiteState.Unknown, notLooked.WebsiteState);
        Assert.Empty(notLooked.Findings);

        var noSite = await Add(manager, new { name = "Studio Noa", groupId = ProspectGroupDefaults.Beauty, phone = Phone(), source = "Google Maps", noWebsite = true });
        Assert.Equal(WebsiteState.NotFound, noSite.WebsiteState);
        Assert.Equal("Google Maps", noSite.WebsiteSearchNote);
        Assert.NotNull(noSite.WebsiteSearchedAt);
        Assert.Equal([ProspectFinding.NoWebsite], noSite.Findings);
    }

    [Fact]
    public async Task The_same_phone_or_site_is_not_added_twice()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var phone = "050-" + Random.Shared.Next(1_000_000, 9_999_999);
        var host = Host();
        app.Sites.Sites[host] = "<html></html>";
        await Add(manager, new { name = "Accountant A", groupId = ProspectGroupDefaults.Professional, phone, website = "www." + host });

        var samePhone = await manager.PostJson("/api/prospects", new { name = "Other", phone = "+972 " + phone[1..] });
        Assert.Equal(HttpStatusCode.Conflict, samePhone.StatusCode);
        var sameSite = await manager.PostJson("/api/prospects", new { name = "Other", website = $"http://{host}/about" });
        Assert.Equal(HttpStatusCode.Conflict, sameSite.StatusCode);
    }

    [Fact]
    public async Task Messages_are_drafted_from_the_findings_in_three_languages()
    {
        var host = Host();
        app.Sites.Sites[host] = "<html><head><meta name=\"viewport\" content=\"width=device-width\"></head><body><form><textarea></textarea></form><a href='https://wa.me/1'>wa</a></body></html>";
        var manager = await app.ClientFor(CrmApp.Manager);
        var p = await Add(manager, new { name = "Yoga Bat Yam", groupId = ProspectGroupDefaults.Beauty, city = "בת ים", website = host, contactPerson = "Dana" });
        Assert.Equal([ProspectFinding.NoBooking], p.Findings);

        var he = await (await manager.PostJson($"/api/prospects/{p.Id}/message", new { language = "he" })).Read<Message>();
        Assert.StartsWith("שלום Dana,", he.Text);
        Assert.Contains("בבת ים", he.Text);
        Assert.Contains("לקבוע תור אונליין", he.Text);
        Assert.Contains("Yoga Bat Yam", he.Text);
        Assert.Contains("Sarah", he.Text); // signed with the user's name

        var ru = await (await manager.PostJson($"/api/prospects/{p.Id}/message", new { language = "ru" })).Read<Message>();
        Assert.Contains("записаться онлайн", ru.Text);

        var follow = await (await manager.PostJson($"/api/prospects/{p.Id}/message", new { language = "en", kind = "followup" })).Read<Message>();
        Assert.Equal("followup", follow.Kind);
        Assert.Contains("previous message", follow.Text);
    }

    [Fact]
    public async Task Contact_plans_a_follow_up_and_due_ones_come_first()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var p = await Add(manager, new { name = $"Lawyer {Guid.NewGuid():N}"[..20], groupId = ProspectGroupDefaults.Professional, phone = Phone() });

        var contacted = await (await manager.PostAsync($"/api/prospects/{p.Id}/contacted", null)).Read<ProspectDto>();
        Assert.Equal(ProspectStatus.Contacted, contacted.Status);
        Assert.Equal(1, contacted.ContactCount);
        Assert.InRange(contacted.NextContactAt!.Value, DateTime.UtcNow.AddDays(3.9), DateTime.UtcNow.AddDays(4.1));

        Assert.DoesNotContain(await (await manager.GetAsync("/api/prospects?due=true")).Read<List<ProspectDto>>(), x => x.Id == p.Id);
        await app.WithDb(async db => (await db.Prospects.SingleAsync(x => x.Id == p.Id)).NextContactAt = DateTime.UtcNow.AddHours(-1));

        Assert.Contains(await (await manager.GetAsync("/api/prospects?due=true")).Read<List<ProspectDto>>(), x => x.Id == p.Id);
        Assert.Equal(p.Id, (await (await manager.GetAsync("/api/prospects")).Read<List<ProspectDto>>()).First().Id);
        var stats = await (await manager.GetAsync("/api/prospects/stats")).Read<Stats>();
        Assert.True(stats.FollowUpsDue >= 1);
        Assert.True(stats.ByStatus["Contacted"] >= 1);

        using var scope = app.Services.CreateScope();
        var digest = await scope.ServiceProvider.GetRequiredService<DigestService>().BuildAsync(await app.UserId(CrmApp.Admin), DateTime.UtcNow);
        Assert.True(digest!.Contains("Follow up with businesses"), digest);
        Assert.True(digest!.Contains(System.Net.WebUtility.HtmlEncode(p.Name)), digest);
    }

    [Fact]
    public async Task A_business_becomes_a_client_once()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var p = await Add(manager, new { name = "Garage Tal", groupId = ProspectGroupDefaults.Auto, phone = Phone(), contactPerson = "Tal", city = "Holon", source = "B144" });
        var first = await (await manager.PostAsync($"/api/prospects/{p.Id}/client", null)).Read<ProspectDto>();
        Assert.NotNull(first.LeadId);
        var second = await (await manager.PostAsync($"/api/prospects/{p.Id}/client", null)).Read<ProspectDto>();
        Assert.Equal(first.LeadId, second.LeadId);

        await app.WithDb(async db =>
        {
            var lead = await db.Leads.SingleAsync(l => l.Id == first.LeadId);
            Assert.Equal("Tal", lead.Name);
            Assert.Equal("Garage Tal", lead.Company);
            Assert.Equal("Outreach · B144", lead.Source);
        });
    }

    [Fact]
    public async Task Edits_are_validated_and_viewers_only_read()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostJson("/api/prospects", new { name = " " })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostJson("/api/prospects", new { name = "X", website = "http://10.0.0.1/admin" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostJson("/api/prospects", new { name = "X", website = "localhost:8080" })).StatusCode);

        var p = await Add(manager, new { name = "Salon Noa", groupId = ProspectGroupDefaults.Beauty, phone = Phone() });
        var updated = await (await manager.PutJson($"/api/prospects/{p.Id}", new { name = "Salon Noa", groupId = ProspectGroupDefaults.Beauty, phone = p.Phone, status = "Replied", notes = "Call after 17:00" })).Read<ProspectDto>();
        Assert.Equal(ProspectStatus.Replied, updated.Status);
        Assert.Equal("Call after 17:00", updated.Notes);

        var viewer = await app.ClientFor(CrmApp.Viewer);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync("/api/prospects")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostJson("/api/prospects", new { name = "Y" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsync($"/api/prospects/{p.Id}/contacted", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.DeleteAsync($"/api/prospects/{p.Id}")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await manager.DeleteAsync($"/api/prospects/{p.Id}")).StatusCode);
    }

    [Fact]
    public async Task Default_groups_exist_and_custom_groups_can_be_added_archived_and_deleted()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var groups = await (await manager.GetAsync("/api/prospect-groups")).Read<List<Group>>();
        Assert.Contains(groups, g => g.Id == ProspectGroupDefaults.Clinic && g.NeedsBooking && g.OfferHe != null);

        // A new group with its own offer: the draft uses it
        var bakery = await (await manager.PostJson("/api/prospect-groups", new
        {
            name = "Bakeries", isActive = true, needsBooking = false,
            offerHe = "אני בונה מערכת הזמנות עוגות אונליין.", offerRu = "Я делаю онлайн-заказ тортов.",
        })).Read<Group>();
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostJson("/api/prospect-groups", new { name = "bakeries", isActive = true })).StatusCode);

        var p = await Add(manager, new { name = "Ugat Shira", groupId = bakery.Id, phone = Phone() });
        Assert.Equal("Bakeries", p.GroupName);
        var he = await (await manager.PostJson($"/api/prospects/{p.Id}/message", new { language = "he" })).Read<Message>();
        Assert.Contains("הזמנות עוגות אונליין", he.Text);
        var en = await (await manager.PostJson($"/api/prospects/{p.Id}/message", new { language = "en" })).Read<Message>();
        Assert.Contains("small automations", en.Text); // no English offer: the general one

        var filtered = await (await manager.GetAsync($"/api/prospects?groupId={bakery.Id}")).Read<List<ProspectDto>>();
        Assert.Equal(p.Id, Assert.Single(filtered).Id);

        // Archived: kept with its businesses, but no new business can join it
        var archived = await (await manager.PutJson($"/api/prospect-groups/{bakery.Id}", new { name = "Bakeries", isActive = false, needsBooking = false })).Read<Group>();
        Assert.False(archived.IsActive);
        Assert.Equal(1, archived.ProspectCount);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostJson("/api/prospects", new { name = "Another bakery", groupId = bakery.Id })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await manager.PutJson($"/api/prospects/{p.Id}", new { name = "Ugat Shira", groupId = bakery.Id, phone = p.Phone, notes = "still fine" })).StatusCode);

        // Deleted: the business stays, without a group
        Assert.Equal(HttpStatusCode.NoContent, (await manager.DeleteAsync($"/api/prospect-groups/{bakery.Id}")).StatusCode);
        var after = await (await manager.GetAsync($"/api/prospects/{p.Id}")).Read<ProspectDto>();
        Assert.Null(after.GroupId);
        Assert.Contains(await (await manager.GetAsync("/api/prospects?noGroup=true")).Read<List<ProspectDto>>(), x => x.Id == p.Id);

        var viewer = await app.ClientFor(CrmApp.Viewer);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync("/api/prospect-groups")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostJson("/api/prospect-groups", new { name = "X", isActive = true })).StatusCode);
    }

    [Theory]
    [InlineData("127.0.0.1", false)]
    [InlineData("10.1.2.3", false)]
    [InlineData("172.20.0.5", false)]
    [InlineData("192.168.1.10", false)]
    [InlineData("169.254.169.254", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("::1", false)]
    [InlineData("fd00::1", false)]
    [InlineData("::ffff:10.0.0.1", false)]
    [InlineData("8.8.8.8", true)]
    [InlineData("2a00:1450:4001:80b::200e", true)]
    public void Only_public_addresses_are_fetched(string ip, bool expected) =>
        Assert.Equal(expected, SiteFetcher.IsPublic(IPAddress.Parse(ip)));

    [Theory]
    [InlineData("+972 50-123-4567", "501234567")]
    [InlineData("050 1234567", "501234567")]
    [InlineData("03-1234567", "31234567")]
    [InlineData("12", null)]
    public void Phones_compare_without_country_code(string phone, string? key) =>
        Assert.Equal(key, ProspectMatcher.PhoneKey(phone));

    private record ImportResult(int Created, int Audited, List<ImportSkip> Skipped);
    private record ImportSkip(string Name, string Reason);

    [Fact]
    public async Task A_research_list_is_imported_with_scores_and_duplicates_skipped()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var existingPhone = Phone();
        await Add(manager, new { name = "Already here", phone = existingPhone });
        var host = Host();
        app.Sites.Sites[host] = "<html><body>old site © 2012</body></html>";
        var phone = Phone();

        var res = await manager.PostJson("/api/prospects/import", new
        {
            items = new object[]
            {
                new { name = "Garage Top", groupId = ProspectGroupDefaults.Auto, phone, score = 94, notes = "1332 reviews", source = "Google Maps" },
                new { name = "Old Site Clinic", groupId = ProspectGroupDefaults.Clinic, website = host, score = 70 },
                new { name = "Same phone again", phone = "+972 " + phone[1..] },
                new { name = "Duplicate of existing", phone = existingPhone },
                new { name = "Bad score", score = 150 },
                new { name = "Archived group?", groupId = Guid.NewGuid() },
            },
        });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var result = await res.Read<ImportResult>();
        Assert.Equal(2, result.Created);
        Assert.Equal(1, result.Audited);
        Assert.Equal(["Same phone again", "Duplicate of existing", "Bad score", "Archived group?"], result.Skipped.Select(s => s.Name));

        var list = await (await manager.GetAsync("/api/prospects?q=Old Site Clinic")).Read<List<ProspectDto>>();
        var clinic = Assert.Single(list);
        Assert.Equal(70, clinic.Score);
        Assert.Equal(ProspectStatus.Researched, clinic.Status);
        Assert.Contains(ProspectFinding.Outdated, clinic.Findings);

        var viewer = await app.ClientFor(CrmApp.Viewer);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostJson("/api/prospects/import", new { items = new[] { new { name = "x" } } })).StatusCode);
    }

}
