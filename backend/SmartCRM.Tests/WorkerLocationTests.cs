using SmartCRM.API.Services;
using SmartCRM.Core.Entities;
using static SmartCRM.Tests.FakeJobFeed;

namespace SmartCRM.Tests;

/// <summary>Where the worker must be (Michael works from Israel), kept apart from where the client is.</summary>
public class WorkerLocationTests
{
    [Theory]
    [InlineData("Need a React developer. US only.")]
    [InlineData("Shopify fixes (USA-based only)")]
    [InlineData("Brazil only - Laravel API")]
    [InlineData("Only Indian freelancers please, Node.js backend")]
    [InlineData("This project is only for candidates from Pakistan")]
    [InlineData("You must be based in Portugal for tax reasons.")]
    [InlineData("Developer needs to live in Germany")]
    [InlineData("Open to US citizens with a green card")]
    [InlineData("Applicants must be authorized to work in the United States.")]
    [InlineData("Right to work in the UK is required")]
    [InlineData("Residents of Canada only")]
    [InlineData("Requires an active security clearance")]
    [InlineData("W2 only, no C2C")]
    [InlineData("Remote (US only), contract")]
    public void A_limit_that_leaves_Israel_out_excludes(string text) =>
        Assert.Equal(LocationFit.Excluded, WorkerLocation.Check(null, text).Fit);

    [Theory]
    [InlineData("We are a US-based startup building a CRM.")]
    [InlineData("My shop is in Brazil, the site is in Portuguese.")]
    [InlineData("Our customers are in the UK and Ireland.")]
    [InlineData("Build a dashboard for the Indian market")]
    [InlineData("Please contact us only through the platform chat.")]
    [InlineData("English only, fixed price only.")]
    [InlineData("The app is only in Spanish for now.")]
    [InlineData("Plugin for a dental clinic in Indiana")]
    [InlineData("Remote, worldwide. Israel or anywhere else.")]
    [InlineData("Remote (contract)")]
    [InlineData("Israel only")]
    [InlineData("Location: United Kingdom.")]
    public void The_clients_place_and_ordinary_words_are_not_limits(string text) =>
        Assert.Equal(LocationFit.Open, WorkerLocation.Check(null, text).Fit);

    [Theory]
    [InlineData("Acme | Engineer | REMOTE (US) | Contract", "remote (US)")]
    [InlineData("Remote (Americas or Europe), part-time", "remote (Americas or Europe)")]
    [InlineData("Europe only, CET hours", "Europe only")]
    [InlineData("US citizens preferred", "US citizens")]
    [InlineData("We sponsor no work visa", "work authorization mentioned")]
    [InlineData("This is an on-site role in Berlin", "on-site work mentioned")]
    [InlineData("US only, but worldwide applicants are welcome", "US only")]
    public void An_unclear_limit_is_a_question(string text, string detail)
    {
        var v = WorkerLocation.Check(null, text);
        Assert.Equal(LocationFit.Unclear, v.Fit);
        Assert.Equal(detail, v.Detail);
    }

    [Theory]
    [InlineData(new[] { "Germany", "Poland" }, LocationFit.Excluded)]
    [InlineData(new[] { "United Kingdom" }, LocationFit.Excluded)]
    [InlineData(new[] { "USA" }, LocationFit.Excluded)]
    [InlineData(new[] { "Israel", "Cyprus" }, LocationFit.Open)]
    [InlineData(new[] { "Anywhere in the World" }, LocationFit.Open)]
    [InlineData(new[] { "EMEA" }, LocationFit.Open)]
    [InlineData(new[] { "Europe" }, LocationFit.Unclear)]
    [InlineData(new[] { "Cyprus" }, LocationFit.Unclear)] // not in the list of places: asked, not refused
    [InlineData(new[] { "Albania", "Andorra", "Austria", "Belarus", "Cyprus" }, LocationFit.Excluded)] // countries named, Israel not
    public void A_boards_region_list_decides_first(string[] regions, LocationFit fit) =>
        Assert.Equal(fit, WorkerLocation.Check(regions, "Nothing about places here.").Fit);

    [Fact]
    public void Board_regions_are_split_and_lose_only()
    {
        Assert.Equal(["UK", "USA"], JobBoards.Regions("UK,  USA"));
        Assert.Equal(["USA"], JobBoards.Regions("USA Only"));
        Assert.Null(JobBoards.Regions(" "));
    }

    [Fact]
    public void A_location_limit_is_marked_not_dropped()
    {
        var c = LeadCriteria.From(new LeadSearchSettings());
        LeadVerdict Score(string title, string description) =>
            LeadScorer.Evaluate(Listing(Guid.NewGuid().ToString("N")[..8], title, ["CRM"], description: description), c, DateTime.UtcNow);

        var free = Score("CRM dashboard", "Build it.");
        var limited = Score("CRM dashboard", "Must be based in Portugal.");
        Assert.True(limited.Keep); // a misread phrase must never hide a listing
        Assert.Contains($"client limits worker location: Must be based in Portugal (−{LeadScorer.LocationLimitPenalty})", limited.Reasons);
        Assert.Equal(Math.Max(0, free.Score - LeadScorer.LocationLimitPenalty), limited.Score);

        var unclear = Score("CRM dashboard | REMOTE (US)", "Build it.");
        Assert.True(unclear.Keep);
        Assert.Contains("location to clarify: remote (US)", unclear.Reasons);
        Assert.Equal(free.Score, unclear.Score); // a question costs nothing

        // The client's own country says nothing about the worker: "brazil" is no longer a default stop word
        var client = Score("CRM dashboard", "My company is in Brazil.");
        Assert.True(client.Keep);
        Assert.DoesNotContain(client.Reasons, r => r.Contains("location"));

        // A board's region list counts too
        var board = JobBoards.Opening("Himalayas", "x", "React developer", "React", "https://example.com", [], null,
            DateTime.UtcNow, ["Germany"]);
        var v = LeadScorer.Evaluate(board, c, DateTime.UtcNow);
        Assert.True(v.Keep);
        Assert.Contains(v.Reasons, r => r.StartsWith("client limits worker location: Germany"));
    }

    [Fact]
    public void We_work_remotely_keeps_the_companys_country_apart()
    {
        const string xml = """
        <rss><channel><item><title>Delta: React Developer</title><region>Anywhere in the World</region>
          <country>🇲🇽 Mexico</country><type>Contract</type><description>React</description>
          <pubDate>Sat, 05 Dec 2026 18:31:39 +0000</pubDate><guid>https://weworkremotely.com/remote-jobs/delta</guid></item>
        </channel></rss>
        """;
        var a = Assert.Single(WeWorkRemotelyFeed.Parse(xml));
        Assert.StartsWith("Company: Delta. Company country: Mexico. Location: Anywhere in the World.", a.Description);
        Assert.Equal(["Anywhere in the World"], a.WorkerRegions);
        Assert.Equal(LocationFit.Open, WorkerLocation.Check(a.WorkerRegions, a.Description).Fit);
    }
}
