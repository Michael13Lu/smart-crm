using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartCRM.API.Controllers;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;

namespace SmartCRM.Tests;

/// <summary>
/// Google search for businesses: results are marked new / in the list / maybe in the list / asked not to be contacted;
/// only place IDs are stored; the CRM's own limits keep it inside Google's free allowance.
/// </summary>
public class PlacesTests(CrmApp app) : IClassFixture<CrmApp>
{
    private record ErrorBody(string Message);

    private static string Unique(string name) => $"TEST — {name} {Guid.NewGuid():N}"[..(name.Length + 16)];
    private static string PlaceId() => "ChIJ" + Guid.NewGuid().ToString("N");

    private static PlaceHit Hit(string placeId, string name, string city = "Holon") =>
        new(placeId, name, $"Herzl St 10, {city}, Israel", "dentist", $"https://maps.google.com/?cid={placeId}", "OPERATIONAL");

    private static async Task<PlaceSearchDto> Search(HttpClient c, string type = "dentist", string city = "Holon", string? pageToken = null,
        string? country = null)
    {
        var res = await c.PostJson("/api/places/search", new { type, city, pageToken, country });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return await res.Read<PlaceSearchDto>();
    }

    private async Task ResetUsage() => await app.WithDb(async db =>
    {
        await db.PlacesUsage.ExecuteDeleteAsync();
        await db.PlacesSettings.ExecuteDeleteAsync();
    });

    private async Task<int> CountProspects()
    {
        var n = 0;
        await app.WithDb(async db => n = await db.Prospects.CountAsync());
        return n;
    }

    [Fact]
    public async Task A_search_marks_what_is_new_and_what_is_already_in_the_list()
    {
        await ResetUsage();
        var manager = await app.ClientFor(CrmApp.Manager);

        // Added from an earlier search: linked by place ID, whatever it is called here.
        var linkedPlace = PlaceId();
        var linked = await (await manager.PostJson("/api/prospects", new { name = Unique("Smile"), city = "Holon", placeId = linkedPlace })).Read<ProspectDto>();
        Assert.Equal(linkedPlace, linked.PlaceId);
        // Typed in by hand before Google search existed: found again by name and city.
        var byHand = await (await manager.PostJson("/api/prospects", new { name = Unique("Dental Levi"), city = "Holon" })).Read<ProspectDto>();
        // Refused, also without a place ID: must never come back as "new".
        var refused = await (await manager.PostJson("/api/prospects", new { name = Unique("Dental Cohen"), city = "Holon" })).Read<ProspectDto>();
        await manager.PostJson($"/api/prospects/{refused.Id}/do-not-contact", new { reason = "Not interested" });

        app.Places.Fail = null;
        app.Places.Results.Clear();
        var fresh = PlaceId();
        app.Places.Results.AddRange([
            Hit(linkedPlace, "Smile Clinic Holon"),
            Hit(PlaceId(), byHand.Name),
            Hit(PlaceId(), refused.Name),
            Hit(fresh, "Brand New Dental"),
        ]);
        app.Places.NextPageToken = "page-2";
        var before = await CountProspects();

        var found = await Search(manager);

        Assert.Equal(("dentist Holon", "he", (string?)"IL", (string?)null), app.Places.Calls[^1]);
        Assert.Equal([PlaceState.InList, PlaceState.MaybeInList, PlaceState.DoNotContact, PlaceState.New], found.Results.Select(r => r.State));
        Assert.Equal(linked.Id, found.Results[0].ProspectId);
        Assert.Equal(byHand.Id, found.Results[1].ProspectId);
        Assert.Contains("asked not to be contacted", found.Results[2].Reason);
        Assert.Null(found.Results[3].ProspectId);
        Assert.Equal("page-2", found.NextPageToken);
        Assert.Equal(1, found.Usage.Today);

        // Searching saves nothing: Google's names stay in Google.
        Assert.Equal(before, await CountProspects());

        // "This is the same business": link it, and the next search knows it for sure.
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PostJson("/api/places/link", new { prospectId = byHand.Id, placeId = found.Results[1].PlaceId })).StatusCode);
        var again = await Search(manager);
        Assert.Equal(PlaceState.InList, again.Results[1].State);
        // A place belongs to one business only.
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostJson("/api/places/link", new { prospectId = refused.Id, placeId = linkedPlace })).StatusCode);

        // Adding the new one keeps its place ID; adding it twice is refused, by place, whatever the name.
        var added = await manager.PostJson("/api/prospects", new { name = Unique("New Dental"), city = "Holon", placeId = fresh });
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        var twice = await manager.PostJson("/api/prospects", new { name = Unique("Other name"), placeId = fresh });
        Assert.Equal(HttpStatusCode.Conflict, twice.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostJson("/api/prospects", new { name = Unique("Bad"), placeId = "x y" })).StatusCode);
    }

    [Fact]
    public async Task The_crm_stops_before_googles_free_allowance_and_says_why()
    {
        await ResetUsage();
        var manager = await app.ClientFor(CrmApp.Manager);
        app.Places.Fail = null;
        app.Places.Results.Clear();

        var calls = app.Places.Calls.Count;
        await app.WithDb(db =>
        {
            db.PlacesUsage.Add(new PlacesUsage { Day = DateOnly.FromDateTime(DateTime.UtcNow), Requests = PlacesSettings.DefaultDailyLimit });
            return Task.CompletedTask;
        });
        var res = await manager.PostJson("/api/places/search", new { type = "garage", city = "Bat Yam" });
        Assert.Equal((HttpStatusCode)429, res.StatusCode);
        Assert.Contains("limit", (await res.Read<ErrorBody>()).Message);
        Assert.Equal(calls, app.Places.Calls.Count); // Google was not called

        // The month counts too (earlier days of this month), unless today is the 1st.
        await ResetUsage();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (today.Day > 1)
        {
            await app.WithDb(db =>
            {
                db.PlacesUsage.Add(new PlacesUsage { Day = today.AddDays(-1), Requests = PlacesSettings.DefaultMonthlyLimit });
                return Task.CompletedTask;
            });
            var month = await manager.PostJson("/api/places/search", new { type = "garage", city = "Bat Yam" });
            Assert.Equal((HttpStatusCode)429, month.StatusCode);
            Assert.Contains("month", (await month.Read<ErrorBody>()).Message);
        }
    }

    [Fact]
    public async Task Without_a_key_or_with_a_refused_key_the_user_sees_what_to_do()
    {
        await ResetUsage();
        var manager = await app.ClientFor(CrmApp.Manager);
        try
        {
            app.Places.IsConfigured = false;
            var off = await manager.PostJson("/api/places/search", new { type = "garage", city = "Holon" });
            Assert.Equal(HttpStatusCode.ServiceUnavailable, off.StatusCode);
            Assert.Contains("GOOGLE_PLACES_API_KEY", (await off.Read<ErrorBody>()).Message);
            var status = await (await manager.GetAsync("/api/places/status")).Read<PlacesStatusDto>();
            Assert.False(status.Configured);

            app.Places.IsConfigured = true;
            app.Places.Fail = "Google refused the key";
            var refused = await manager.PostJson("/api/places/search", new { type = "garage", city = "Holon" });
            Assert.Equal(HttpStatusCode.BadGateway, refused.StatusCode);
            Assert.Contains("refused the key", (await refused.Read<ErrorBody>()).Message);

            Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostJson("/api/places/search", new { type = "", city = "Holon" })).StatusCode);
            var viewer = await app.ClientFor(CrmApp.Viewer);
            Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostJson("/api/places/search", new { type = "garage", city = "Holon" })).StatusCode);
        }
        finally
        {
            app.Places.IsConfigured = true;
            app.Places.Fail = null;
        }
    }

    [Fact]
    public async Task Settings_show_the_spend_take_new_limits_and_never_go_above_the_free_allowance()
    {
        await ResetUsage();
        var manager = await app.ClientFor(CrmApp.Manager);
        app.Places.Fail = null;
        app.Places.Results.Clear();

        var start = await (await manager.GetAsync("/api/places/status")).Read<PlacesStatusDto>();
        Assert.Equal(PlacesSettings.DefaultDailyLimit, start.DailyLimit);
        Assert.Equal(PlacesSettings.DefaultMonthlyLimit, start.MonthlyLimit);
        Assert.Equal(PlacesSettings.GoogleFreePerMonth, start.FreePerMonth);
        Assert.Equal(0, start.Month);
        Assert.Equal(0m, start.EstimatedCostUsd);
        Assert.Equal(6, start.History.Count);
        Assert.Empty(start.Warnings);

        // Above Google's free allowance, or a day above the month: refused.
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PutJson("/api/places/settings", new { dailyLimit = 100, monthlyLimit = 6000 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PutJson("/api/places/settings", new { dailyLimit = 500, monthlyLimit = 400 })).StatusCode);
        var viewer = await app.ClientFor(CrmApp.Viewer);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PutJson("/api/places/settings", new { dailyLimit = 1, monthlyLimit = 2 })).StatusCode);

        // A tight limit and a Free Trial that ends soon: both show up as reminders.
        var trialEnd = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(5);
        var saved = await manager.PutJson("/api/places/settings", new { dailyLimit = 2, monthlyLimit = 2, trialEndsOn = trialEnd });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var s = await saved.Read<PlacesStatusDto>();
        Assert.Equal((2, 2, trialEnd), (s.DailyLimit, s.MonthlyLimit, s.TrialEndsOn));
        Assert.Contains(s.Warnings, w => w.Contains("Free Trial ends in 5 days"));

        await Search(manager);
        await Search(manager);
        var full = await manager.PostJson("/api/places/search", new { type = "dentist", city = "Holon" });
        Assert.Equal((HttpStatusCode)429, full.StatusCode); // the new limit holds
        var after = await (await manager.GetAsync("/api/places/status")).Read<PlacesStatusDto>();
        Assert.Equal(2, after.Month);
        Assert.Equal(2, after.History[0].Requests);
        Assert.Contains(after.Warnings, w => w.Contains("limit of 2 requests is used up"));

        // The morning digest says the same.
        using var scope = app.Services.CreateScope();
        var digest = await scope.ServiceProvider.GetRequiredService<DigestService>().BuildAsync(await app.UserId(CrmApp.Admin), DateTime.UtcNow);
        Assert.Contains("Google search", digest);
        Assert.Contains("Free Trial ends in", digest);

        await ResetUsage();
    }

    [Fact]
    public void Cost_and_reminders_follow_the_free_allowance_and_the_trial_date()
    {
        Assert.Equal(0m, PlacesBudget.Cost(PlacesSettings.GoogleFreePerMonth));
        Assert.Equal(32m, PlacesBudget.Cost(PlacesSettings.GoogleFreePerMonth + 1000));

        var today = new DateOnly(2026, 12, 5);
        var s = new PlacesSettings { MonthlyLimit = 1000 };
        Assert.Empty(PlacesBudget.Reminders(s, 799, today));
        Assert.Contains("800 of 1000", Assert.Single(PlacesBudget.Reminders(s, 800, today)));

        s.TrialEndsOn = today.AddDays(15);
        Assert.Empty(PlacesBudget.Reminders(s, 0, today)); // too early to remind
        s.TrialEndsOn = today.AddDays(1);
        Assert.Contains("ends in 1 day ", Assert.Single(PlacesBudget.Reminders(s, 0, today)));
        s.TrialEndsOn = today;
        Assert.Contains("ends today", Assert.Single(PlacesBudget.Reminders(s, 0, today)));
        s.TrialEndsOn = today.AddDays(-3);
        Assert.Contains("ended on", Assert.Single(PlacesBudget.Reminders(s, 0, today)));
        s.TrialEndsOn = today.AddDays(-8);
        Assert.Empty(PlacesBudget.Reminders(s, 0, today)); // stops nagging after a week
    }

    [Fact]
    public async Task Abroad_the_country_goes_into_the_query_and_leans_the_results()
    {
        await ResetUsage();
        var manager = await app.ClientFor(CrmApp.Manager);
        app.Places.Fail = null;
        app.Places.Results.Clear();

        await Search(manager, "dentist", "Berlin", country: "Germany");
        Assert.Equal(("dentist Berlin Germany", "he", (string?)"DE", (string?)null), app.Places.Calls[^1]);
        // A country not in the list: still in the query, no region preference.
        await Search(manager, "dentist", "Tbilisi", country: "Sakartvelo");
        Assert.Equal(("dentist Tbilisi Sakartvelo", "he", (string?)null, (string?)null), app.Places.Calls[^1]);
        // Israel in any spelling is the default search.
        await Search(manager, "dentist", "Holon", country: "ישראל");
        Assert.Equal(("dentist Holon", "he", (string?)"IL", (string?)null), app.Places.Calls[^1]);
        await ResetUsage();
    }

    [Fact]
    public void Empty_parts_are_left_out_of_the_google_request()
    {
        var body = GooglePlacesClient.Body("dentist Holon", "he", null, null);
        Assert.False(body.ContainsKey("regionCode"));
        Assert.False(body.ContainsKey("pageToken"));
        Assert.Equal("IL", GooglePlacesClient.Body("dentist Holon", "he", "IL", "t2")["regionCode"]);
    }

    /// <summary>The price guard: phone, website, rating, reviews or hours would make every search an "Enterprise" request.</summary>
    [Fact]
    public void Google_is_asked_only_for_fields_of_the_cheaper_tier()
    {
        string[] proOrFree =
        [
            "places.id", "places.displayName", "places.formattedAddress", "places.primaryType",
            "places.googleMapsUri", "places.businessStatus", "nextPageToken",
        ];
        var asked = GooglePlacesClient.FieldMask.Split(',');
        Assert.All(asked, f => Assert.Contains(f, proOrFree));
        Assert.DoesNotContain(asked, f => f.Contains("Phone") || f.Contains("website") || f.Contains("rating")
                                          || f.Contains("userRatingCount") || f.Contains("OpeningHours") || f == "places.*" || f == "*");
    }

    [Fact]
    public void Google_answers_are_read_without_failing_on_missing_parts()
    {
        var page = GooglePlacesClient.Parse(JsonDocument.Parse("""
            {"places":[{"id":"ChIJabcdefghij","displayName":{"text":"Garage Ron","languageCode":"he"},"formattedAddress":"Holon"},
                       {"displayName":{"text":"no id"}}],
             "nextPageToken":"t2"}
            """).RootElement);
        Assert.Single(page.Places);
        Assert.Equal("Garage Ron", page.Places[0].Name);
        Assert.Equal("t2", page.NextPageToken);
        Assert.Empty(GooglePlacesClient.Parse(JsonDocument.Parse("{}").RootElement).Places);
    }
}
