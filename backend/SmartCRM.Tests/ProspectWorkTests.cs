using System.Net;
using Microsoft.Extensions.DependencyInjection;
using SmartCRM.API.Controllers;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;

namespace SmartCRM.Tests;

/// <summary>After a business is found: the communication log, "do not contact", meetings, the score parts, the funnel.</summary>
public class ProspectWorkTests(CrmApp app) : IClassFixture<CrmApp>
{
    private record Message(string Text);
    private record ConflictBody(string Message);
    private record Check(int Index, ImportVerdict Verdict, string? Reason, Guid? ExistingId);
    private record Task_(Guid Id, string Title, DateTime? DueDate, string Status);

    private static string Mobile() => "05" + Random.Shared.Next(10_000_000, 99_999_999);
    private static string Unique(string name) => $"TEST — {name} {Guid.NewGuid():N}"[..(name.Length + 16)];

    private async Task<ProspectDto> Add(HttpClient client, object body)
    {
        var res = await client.PostJson("/api/prospects", body);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return await res.Read<ProspectDto>();
    }

    private static async Task<ProspectDto> Get(HttpClient c, Guid id) => await (await c.GetAsync($"/api/prospects/{id}")).Read<ProspectDto>();
    private static async Task<List<ContactDto>> Log(HttpClient c, Guid id) => await (await c.GetAsync($"/api/prospects/{id}/contacts")).Read<List<ContactDto>>();

    /// <summary>A wall-clock time in Israel a few days ago, so the meeting can be summed up in the test.</summary>
    private static DateTime PastLocal(int daysAgo, int hour = 10) =>
        IsraelTime.ToLocal(DateTime.UtcNow).Date.AddDays(-daysAgo).AddHours(hour);

    [Fact]
    public async Task Each_contact_is_logged_with_its_author_and_moves_the_card()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var p = await Add(manager, new { name = Unique("Garage"), phone = Mobile() });

        // The old button still works without a body: a message, no answer yet, follow-up in 4 days.
        var contacted = await (await manager.PostAsync($"/api/prospects/{p.Id}/contacted", null)).Read<ProspectDto>();
        Assert.Equal(ProspectStatus.Contacted, contacted.Status);

        var call = await manager.PostJson($"/api/prospects/{p.Id}/contacts", new { kind = "Call", outcome = "Interested", text = "Wants online booking" });
        Assert.Equal(HttpStatusCode.OK, call.StatusCode);
        var after = await Get(manager, p.Id);
        Assert.Equal(ProspectStatus.Replied, after.Status);
        Assert.Equal(2, after.ContactCount);
        Assert.Equal(ContactOutcome.Interested, after.LastOutcome);
        Assert.InRange(after.NextContactAt!.Value, DateTime.UtcNow.AddHours(23), DateTime.UtcNow.AddHours(25)); // my move: tomorrow

        var log = await Log(manager, p.Id);
        Assert.Equal([ContactKind.Call, ContactKind.Message], log.Select(c => c.Kind));
        Assert.All(log, c => Assert.False(string.IsNullOrEmpty(c.CreatedByName)));

        // Corrections keep who made them; the system's own entries cannot be changed.
        var edited = await (await manager.PutJson($"/api/prospects/{p.Id}/contacts/{log[0].Id}", new { text = "Wants online booking + reminders", outcome = "Interested" })).Read<ContactDto>();
        Assert.NotNull(edited.EditedAt);
        Assert.False(string.IsNullOrEmpty(edited.EditedByName));

        var viewer = await app.ClientFor(CrmApp.Viewer);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostJson($"/api/prospects/{p.Id}/contacts", new { kind = "Note", outcome = "None", text = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostJson($"/api/prospects/{p.Id}/contacts", new { kind = "Note", outcome = "None" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostJson($"/api/prospects/{p.Id}/contacts",
            new { kind = "Call", outcome = "None", occurredAtLocal = IsraelTime.ToLocal(DateTime.UtcNow).AddDays(2) })).StatusCode);
    }

    [Fact]
    public async Task A_refusal_is_final_until_the_mark_is_removed_on_purpose()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var phone = Mobile();
        var name = Unique("Dentist");
        var p = await Add(manager, new { name, phone, address = "Herzl 5", noWebsite = true });
        var meeting = await manager.PostJson($"/api/prospects/{p.Id}/meetings", new { startsAtLocal = IsraelTime.ToLocal(DateTime.UtcNow).AddDays(3) });
        Assert.Equal(HttpStatusCode.Created, meeting.StatusCode);

        await manager.PostJson($"/api/prospects/{p.Id}/contacts", new { kind = "Call", outcome = "Refused", text = "Not interested, asked not to call" });
        var refused = await Get(manager, p.Id);
        Assert.True(refused.DoNotContact);
        Assert.Equal(ProspectStatus.Lost, refused.Status);
        Assert.Null(refused.NextContactAt);
        Assert.Null(refused.NextMeetingAt); // the planned meeting was cancelled

        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostJson($"/api/prospects/{p.Id}/message", new { language = "he" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsync($"/api/prospects/{p.Id}/contacted", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostJson($"/api/prospects/{p.Id}/meetings", new { startsAtLocal = IsraelTime.ToLocal(DateTime.UtcNow).AddDays(5) })).StatusCode);

        // A new list or search never brings them back, not even as a "possible" duplicate under another name.
        var checks = await (await manager.PostJson("/api/prospects/import/check",
            new { items = new object[] { new { name, phone }, new { name = Unique("Other name"), phone } } })).Read<List<Check>>();
        Assert.All(checks, c => Assert.Equal(ImportVerdict.Duplicate, c.Verdict));
        Assert.All(checks, c => Assert.StartsWith("Asked not to be contacted", c.Reason));

        // Removing the mark needs a reason; both steps stay in the log.
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostJson($"/api/prospects/{p.Id}/allow-contact", new { reason = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PostJson($"/api/prospects/{p.Id}/allow-contact", new { reason = "They called back themselves" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await manager.PostJson($"/api/prospects/{p.Id}/message", new { language = "he" })).StatusCode);
        var log = await Log(manager, p.Id);
        Assert.Contains(log, c => c.Automatic && c.Text.Contains("removed: They called back themselves"));
        Assert.Contains(log, c => c.Automatic && c.Text.StartsWith("Meeting cancelled"));
    }

    [Fact]
    public async Task Two_businesses_get_their_own_preparation()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var garage = await Add(manager, new
        {
            name = Unique("Ron Garage"), groupId = ProspectGroupDefaults.Auto, phone = Mobile(), noWebsite = true,
            noWebsiteSource = "Google Maps", rating = 4.9, reviewCount = 1332, language = "ru",
        });
        var host = $"c{Guid.NewGuid():N}"[..12] + ".co.il";
        app.Sites.Sites[host] = "<html><head><meta name=\"viewport\" content=\"width=device-width\"></head><body>© 2025 <a href=\"https://wa.me/972500000000\">WhatsApp</a><form></form></body></html>";
        var clinic = await Add(manager, new { name = Unique("Smile Clinic"), groupId = ProspectGroupDefaults.Clinic, phone = "03-5551234", website = host });

        var when = new { startsAtLocal = IsraelTime.ToLocal(DateTime.UtcNow).AddDays(2), location = "At the garage" };
        var g = await (await manager.PostJson($"/api/prospects/{garage.Id}/meetings", when)).Read<MeetingDto>();
        var c = await (await manager.PostJson($"/api/prospects/{clinic.Id}/meetings", when with { location = "Zoom" })).Read<MeetingDto>();

        Assert.Contains(garage.Name, g.Facts);
        Assert.DoesNotContain(clinic.Name, g.Facts);
        Assert.Contains(clinic.Name, c.Facts);
        Assert.Contains("1332 reviews", g.Facts);
        Assert.Contains("No website", g.Facts);
        Assert.Contains("no online booking", c.Facts);
        // In the business's language: the garage speaks Russian, the clinic Hebrew.
        Assert.Contains("Откуда к вам сейчас приходят новые клиенты?", g.Questions);
        Assert.Contains("כמה תורים יש לכם בשבוע", c.Questions);
        Assert.Contains("One-page website", g.Offers);
        Assert.Contains("Online booking", c.Offers);
        Assert.DoesNotContain("One-page website", c.Offers);
        Assert.Equal(ProspectStatus.Meeting, (await Get(manager, garage.Id)).Status);

        // A fresh draft in another language does not change the saved meeting.
        var en = await (await manager.PostJson($"/api/prospects/{garage.Id}/meetings/{g.Id}/prep", new { language = "en" })).Read<MeetingPrepDraft>();
        Assert.Contains("Where do new clients come from today?", en.Questions);
        var saved = (await (await manager.GetAsync($"/api/prospects/{garage.Id}/meetings")).Read<List<MeetingDto>>()).Single();
        Assert.Equal(g.Questions, saved.Questions);
    }

    [Fact]
    public async Task A_meeting_is_planned_moved_held_and_its_next_step_becomes_a_task()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var p = await Add(manager, new { name = Unique("Barber"), groupId = ProspectGroupDefaults.Beauty, phone = Mobile(), scoreNeed = 90, scoreValue = 50, scoreReach = 60 });
        p = await (await manager.PostAsync($"/api/prospects/{p.Id}/client", null)).Read<ProspectDto>();

        var first = PastLocal(3);
        var m = await (await manager.PostJson($"/api/prospects/{p.Id}/meetings", new { startsAtLocal = first, durationMinutes = 45 })).Read<MeetingDto>();
        Assert.Equal(IsraelTime.ToUtc(first), m.StartsAt);
        Assert.Equal(m.StartsAt, (await Get(manager, p.Id)).NextMeetingAt);

        var moved = await (await manager.PostJson($"/api/prospects/{p.Id}/meetings/{m.Id}/move", new { startsAtLocal = PastLocal(2, 15), reason = "They were busy" })).Read<MeetingDto>();
        Assert.Equal(1, moved.RescheduleCount);
        Assert.Equal(m.StartsAt, moved.FirstStartsAt); // the first date is kept
        Assert.Contains(await Log(manager, p.Id), c => c.Text.StartsWith("Meeting moved from") && c.Text.Contains("They were busy"));

        // Summing up needs a summary and a next step with a date (or an explicit "no next step").
        var url = $"/api/prospects/{p.Id}/meetings/{m.Id}/held";
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostJson(url, new { nextStep = "Send a proposal", nextStepAtLocal = PastLocal(-2) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostJson(url, new { summary = "Talked" })).StatusCode);

        var held = await (await manager.PostJson(url, new
        {
            summary = "Takes bookings by phone, 15 no-shows a month",
            agreements = "Online booking with WhatsApp reminders, start in January",
            impressions = "Interested but worried about the price",
            nextStep = "Send a proposal",
            nextStepAtLocal = PastLocal(-2, 9),
        })).Read<MeetingDto>();
        Assert.Equal(MeetingState.Held, held.State);
        Assert.NotNull(held.NextStepTaskId);

        var task = await (await manager.GetAsync($"/api/tasks/{held.NextStepTaskId}")).Read<Task_>();
        Assert.Contains("Send a proposal", task.Title);
        Assert.Equal(IsraelTime.ToUtc(PastLocal(-2, 9)), task.DueDate);
        var card = await Get(manager, p.Id);
        Assert.Equal(task.DueDate, card.NextContactAt);
        Assert.Equal(72, card.Score); // 90·0.5 + 50·0.3 + 60·0.2; the impressions never change it

        // A refusal only goes through the log, and then nothing reminds me to write to them: the task is closed.
        Assert.Equal(HttpStatusCode.BadRequest,
            (await manager.PostJson($"/api/prospects/{p.Id}/contacted", new { kind = "Call", outcome = "Refused" })).StatusCode);
        await manager.PostJson($"/api/prospects/{p.Id}/contacts", new { kind = "Call", outcome = "Refused", text = "Found someone else" });
        var closed = await (await manager.GetAsync($"/api/tasks/{held.NextStepTaskId}")).Read<Task_>();
        Assert.Equal("Done", closed.Status);
        Assert.Null((await Get(manager, p.Id)).NextContactAt);
    }

    [Fact]
    public async Task The_score_is_computed_from_its_parts_and_the_suggestion_explains_itself()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var p = await Add(manager, new
        {
            name = Unique("Clinic"), groupId = ProspectGroupDefaults.Clinic, phone = Mobile(), contactPerson = "Dr. Levi",
            noWebsite = true, noWebsiteSource = "Google Maps", reviewCount = 120, rating = 4.8,
        });
        var s = await (await manager.GetAsync($"/api/prospects/{p.Id}/score-suggestion")).Read<ScoreSuggestion>();
        Assert.Equal(90, s.Need.Value);
        Assert.Equal(90, s.Value.Value);  // clinics 80 + busy (120 reviews) 10
        Assert.Equal(75, s.Reach.Value);  // 20 + mobile 40 + contact person 15
        Assert.Equal(ProspectScorer.Total(90, 90, 75), s.Score);
        Assert.Contains(s.Value.Reasons, r => r.Contains("120 reviews"));

        // Saving the three parts sets the total, whatever number was typed.
        var saved = await (await manager.PutJson($"/api/prospects/{p.Id}", new
        {
            name = p.Name, groupId = p.GroupId, phone = p.Phone, contactPerson = p.ContactPerson, noWebsite = true,
            reviewCount = 120, rating = 4.8, score = 10, scoreNeed = 90, scoreValue = 90, scoreReach = 75,
        })).Read<ProspectDto>();
        Assert.Equal(87, saved.Score); // (90·50 + 90·30 + 75·20) / 100 = 87
        Assert.Equal(4.8m, saved.Rating);

        // A site nobody looked for: the need part stays unknown instead of guessing.
        var unknown = await Add(manager, new { name = Unique("Unknown"), phone = Mobile() });
        var u = await (await manager.GetAsync($"/api/prospects/{unknown.Id}/score-suggestion")).Read<ScoreSuggestion>();
        Assert.Null(u.Need.Value);
        Assert.Null(u.Score);
    }

    [Theory]
    [InlineData("2027-03-25T10:00:00", "2027-03-25T08:00:00")] // winter time, UTC+2
    [InlineData("2027-03-26T10:00:00", "2027-03-26T07:00:00")] // summer time starts that night: UTC+3
    [InlineData("2026-10-25T10:00:00", "2026-10-25T08:00:00")] // back to winter time
    public async Task Meeting_times_are_israel_time_across_the_clock_change(string local, string utc)
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var p = await Add(manager, new { name = Unique("Time"), phone = Mobile() });
        var m = await (await manager.PostJson($"/api/prospects/{p.Id}/meetings", new { startsAtLocal = DateTime.Parse(local) })).Read<MeetingDto>();
        Assert.Equal(DateTime.Parse(utc), m.StartsAt);
    }

    [Fact]
    public async Task A_time_skipped_by_the_clock_change_is_refused()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var p = await Add(manager, new { name = Unique("Gap"), phone = Mobile() });
        var res = await manager.PostJson($"/api/prospects/{p.Id}/meetings", new { startsAtLocal = new DateTime(2027, 3, 26, 2, 30, 0) });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task A_cancelled_or_missed_meeting_asks_for_a_new_contact_and_cannot_be_moved()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var p = await Add(manager, new { name = Unique("No show"), phone = Mobile() });
        var m = await (await manager.PostJson($"/api/prospects/{p.Id}/meetings", new { startsAtLocal = PastLocal(1) })).Read<MeetingDto>();
        var missed = await (await manager.PostJson($"/api/prospects/{p.Id}/meetings/{m.Id}/cancel", new { noShow = true })).Read<MeetingDto>();
        Assert.Equal(MeetingState.NoShow, missed.State);
        Assert.InRange((await Get(manager, p.Id)).NextContactAt!.Value, DateTime.UtcNow.AddHours(23), DateTime.UtcNow.AddHours(25));
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostJson($"/api/prospects/{p.Id}/meetings/{m.Id}/move", new { startsAtLocal = PastLocal(-1) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostJson($"/api/prospects/{p.Id}/meetings/{m.Id}/held", new { summary = "x", noNextStep = true })).StatusCode);
    }

    [Fact]
    public async Task The_morning_digest_lists_meetings_and_skips_those_who_refused()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var p = await Add(manager, new { name = Unique("Digest meeting"), phone = Mobile() });
        await manager.PostJson($"/api/prospects/{p.Id}/meetings", new { startsAtLocal = PastLocal(1) }); // not summed up yet
        var refused = await Add(manager, new { name = Unique("Digest refused"), phone = Mobile() });
        await manager.PostAsync($"/api/prospects/{refused.Id}/contacted", null);
        await manager.PostJson($"/api/prospects/{refused.Id}/contacts", new { kind = "Call", outcome = "Refused" });
        await app.WithDb(async db =>
        {
            var r = await db.Prospects.FindAsync(refused.Id);
            r!.NextContactAt = DateTime.UtcNow.AddDays(-1); // even with an old date left over
        });

        using var scope = app.Services.CreateScope();
        var digest = await scope.ServiceProvider.GetRequiredService<DigestService>().BuildAsync(await app.UserId(CrmApp.Admin), DateTime.UtcNow);
        Assert.Contains("Meetings", digest);
        Assert.Contains("sum up:", digest);
        Assert.Contains(p.Name, digest);
        Assert.DoesNotContain(refused.Name, digest);
    }

    [Fact]
    public async Task The_funnel_counts_stages_and_tells_how_each_score_band_replies()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var group = await (await manager.PostJson("/api/prospect-groups", new { name = Unique("Funnel"), isActive = true, needsBooking = false })).Read<ProspectGroupDto>();
        var high = await Add(manager, new { name = Unique("High"), groupId = group.Id, phone = Mobile(), score = 85 });
        var low = await Add(manager, new { name = Unique("Low"), groupId = group.Id, phone = Mobile(), score = 20 });
        await Add(manager, new { name = Unique("Untouched"), groupId = group.Id, phone = Mobile() });
        await manager.PostJson($"/api/prospects/{high.Id}/contacts", new { kind = "Message", outcome = "Replied" });
        var m = await (await manager.PostJson($"/api/prospects/{high.Id}/meetings", new { startsAtLocal = PastLocal(1) })).Read<MeetingDto>();
        await manager.PostJson($"/api/prospects/{high.Id}/meetings/{m.Id}/held", new { summary = "Good talk", noNextStep = true });
        await manager.PostAsync($"/api/prospects/{low.Id}/contacted", null);

        var funnel = await (await manager.GetAsync("/api/prospects/funnel")).Read<FunnelDto>();
        var row = funnel.ByGroup.Single(r => r.Key == group.Id.ToString());
        Assert.Equal((3, 2, 1, 1, 0), (row.Total, row.Contacted, row.Replied, row.Meetings, row.Won));
        Assert.True(funnel.ByScore.Single(b => b.Band == "80–100").Replied >= 1);
        Assert.True(funnel.ByScore.Single(b => b.Band == "0–39").Contacted >= 1);
    }

    [Fact]
    public async Task Prices_from_the_catalogue_go_into_the_preparation_and_the_client_sees_the_history()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var offers = await (await manager.GetAsync("/api/service-offers")).Read<List<ServiceOfferDto>>();
        var site = offers.Single(o => o.Name == "One-page website");
        var priced = await manager.PutJson($"/api/service-offers/{site.Id}", new
        {
            site.Name, site.Description, priceFrom = 1500, priceTo = 2500, currency = "ILS", site.Days, site.Solves, isActive = true, approved = true,
        });
        Assert.Equal(HttpStatusCode.OK, priced.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PutJson($"/api/service-offers/{site.Id}", new { name = "x", priceFrom = 500, priceTo = 100 })).StatusCode);

        var p = await Add(manager, new { name = Unique("Bakery"), phone = Mobile(), noWebsite = true });
        var m = await (await manager.PostJson($"/api/prospects/{p.Id}/meetings", new { startsAtLocal = PastLocal(1) })).Read<MeetingDto>();
        Assert.Contains("1,500–2,500 ILS", m.Offers);

        await manager.PostJson($"/api/prospects/{p.Id}/meetings/{m.Id}/held", new
        {
            summary = "Wants a page with the menu", agreements = "One-page site with the menu", nextStep = "Send the proposal", nextStepAtLocal = PastLocal(-1),
        });
        var proposal = await (await manager.PostJson($"/api/prospects/{p.Id}/meetings/{m.Id}/proposal", new { language = "en" })).Read<TextDto>();
        Assert.Contains("One-page site with the menu", proposal.Text);
        Assert.Contains("One-page website — 1,500–2,500 ILS", proposal.Text);
        // It goes to the client: no internal tags, no "price not set", not my own to-do.
        Assert.DoesNotContain("answers:", proposal.Text);
        Assert.DoesNotContain("price not set", proposal.Text);
        Assert.DoesNotContain("Send the proposal", proposal.Text);

        // After "Make client" the client card finds the business, its log and meetings.
        var client = await (await manager.PostAsync($"/api/prospects/{p.Id}/client", null)).Read<ProspectDto>();
        var found = await (await manager.GetAsync($"/api/prospects/by-lead/{client.LeadId}")).Read<ProspectDto>();
        Assert.Equal(p.Id, found.Id);
        Assert.NotEmpty(await Log(manager, found.Id));
    }
}
