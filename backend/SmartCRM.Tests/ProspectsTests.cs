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
    private record Stats(Dictionary<string, int> ByStatus, Dictionary<string, int> ByNiche, int FollowUpsDue, int Total);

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
        var p = await Add(manager, new { name = "Smile Dental", niche = "Clinic", city = "ראשון לציון", website = host, phone = Phone() });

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

    [Fact]
    public async Task A_site_that_does_not_answer_is_noted()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var p = await Add(manager, new { name = "Garage Ofer", niche = "Auto", website = Host() });
        Assert.False(p.SiteReachable);
        Assert.NotNull(p.AuditError);
        Assert.Equal([ProspectFinding.Unreachable], p.Findings);

        var noSite = await Add(manager, new { name = "Studio Lior", niche = "Beauty", phone = Phone() });
        Assert.Equal(ProspectStatus.Found, noSite.Status);
        Assert.Equal([ProspectFinding.NoWebsite], noSite.Findings);
    }

    [Fact]
    public async Task The_same_phone_or_site_is_not_added_twice()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var phone = "050-" + Random.Shared.Next(1_000_000, 9_999_999);
        var host = Host();
        app.Sites.Sites[host] = "<html></html>";
        await Add(manager, new { name = "Accountant A", niche = "Professional", phone, website = "www." + host });

        var samePhone = await manager.PostJson("/api/prospects", new { name = "Other", niche = "Other", phone = "+972 " + phone[1..] });
        Assert.Equal(HttpStatusCode.Conflict, samePhone.StatusCode);
        var sameSite = await manager.PostJson("/api/prospects", new { name = "Other", niche = "Other", website = $"http://{host}/about" });
        Assert.Equal(HttpStatusCode.Conflict, sameSite.StatusCode);
    }

    [Fact]
    public async Task Messages_are_drafted_from_the_findings_in_three_languages()
    {
        var host = Host();
        app.Sites.Sites[host] = "<html><head><meta name=\"viewport\" content=\"width=device-width\"></head><body><form><textarea></textarea></form><a href='https://wa.me/1'>wa</a></body></html>";
        var manager = await app.ClientFor(CrmApp.Manager);
        var p = await Add(manager, new { name = "Yoga Bat Yam", niche = "Beauty", city = "בת ים", website = host, contactPerson = "Dana" });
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
        var p = await Add(manager, new { name = $"Lawyer {Guid.NewGuid():N}"[..20], niche = "Professional", phone = Phone() });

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
        var digest = await scope.ServiceProvider.GetRequiredService<DigestService>().BuildAsync(DateTime.UtcNow);
        Assert.True(digest!.Contains("Follow up with businesses"), digest);
        Assert.True(digest!.Contains(System.Net.WebUtility.HtmlEncode(p.Name)), digest);
    }

    [Fact]
    public async Task A_business_becomes_a_client_once()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var p = await Add(manager, new { name = "Garage Tal", niche = "Auto", phone = Phone(), contactPerson = "Tal", city = "Holon", source = "B144" });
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
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostJson("/api/prospects", new { name = " ", niche = "Other" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostJson("/api/prospects", new { name = "X", niche = "Other", website = "http://10.0.0.1/admin" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostJson("/api/prospects", new { name = "X", niche = "Other", website = "localhost:8080" })).StatusCode);

        var p = await Add(manager, new { name = "Salon Noa", niche = "Beauty", phone = Phone() });
        var updated = await (await manager.PutJson($"/api/prospects/{p.Id}", new { name = "Salon Noa", niche = "Beauty", phone = p.Phone, status = "Replied", notes = "Call after 17:00" })).Read<ProspectDto>();
        Assert.Equal(ProspectStatus.Replied, updated.Status);
        Assert.Equal("Call after 17:00", updated.Notes);

        var viewer = await app.ClientFor(CrmApp.Viewer);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync("/api/prospects")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostJson("/api/prospects", new { name = "Y", niche = "Other" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsync($"/api/prospects/{p.Id}/contacted", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.DeleteAsync($"/api/prospects/{p.Id}")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await manager.DeleteAsync($"/api/prospects/{p.Id}")).StatusCode);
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
        Assert.Equal(key, ProspectsController.PhoneKey(phone));
}
