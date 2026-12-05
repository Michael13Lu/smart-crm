using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;
using static SmartCRM.Tests.FakeJobFeed;

namespace SmartCRM.Tests;

public class FindWorkTests(CrmApp app) : IClassFixture<CrmApp>
{
    private record Lead(Guid Id, string Title, string BudgetText, int BidCount, int Score, string? ScoreReasons, JobLeadStatus Status, Guid? ProjectId);
    private record Settings(bool Enabled, string Skills, string Keywords, string StopWords, decimal MinBudgetUsd, decimal MinHourlyUsd,
        int MaxBids, int MaxAgeHours, bool NotifyTelegram, int NotifyMinScore, DateTime? LastRunAt, string? LastRunSummary, string? LastError);
    private record Link(string Url, string Code);

    private static string Id() => Guid.NewGuid().ToString("N")[..10];

    private async Task<LeadSearchRunResult> Run()
    {
        using var scope = app.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<LeadSearchService>().RunAsync(DateTime.UtcNow, force: true);
    }

    private async Task<List<Lead>> Leads(HttpClient client) => await (await client.GetAsync("/api/find-work")).Read<List<Lead>>();

    private async Task LinkTelegram(string email, long chatId)
    {
        var client = await app.ClientFor(email);
        var link = await (await client.PostAsync("/api/telegram/link", null)).Read<Link>();
        var secret = TelegramClient.WebhookSecret(app.Services.GetRequiredService<IConfiguration>()["Jwt:Secret"]!);
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/telegram/webhook")
        {
            Content = System.Net.Http.Json.JsonContent.Create(new { update_id = 1, message = new { message_id = 1, chat = new { id = chatId }, text = $"/start {link.Code}" } }),
        };
        req.Headers.Add("X-Telegram-Bot-Api-Secret-Token", secret);
        Assert.Equal(HttpStatusCode.OK, (await app.CreateClient().SendAsync(req)).StatusCode);
    }

    [Fact]
    public async Task A_run_keeps_matching_listings_and_drops_the_rest()
    {
        var good = Id(); var stop = Id(); var cheap = Id(); var crowded = Id(); var old = Id(); var offTopic = Id(); var tagged = Id();
        app.Feed.Projects.Clear();
        app.Feed.Projects.AddRange([
            Listing(good, $"CRM dashboard in Next.js {good}", ["C# Programming", "Next.js"], description: "Build an api for a small business"),
            Listing(stop, $"Homework help {stop}", description: "C# homework assignment"),
            Listing(cheap, $"Tiny fix {cheap}", max: 30),
            Listing(crowded, $"Popular one {crowded}", bids: 90),
            Listing(old, $"Old one {old}", hoursAgo: 100),
            Listing(offTopic, $"Logo design {offTopic}", ["Logo Design"], description: "Need a rapid logo"),
            Listing(tagged, $"Clean my sheet {tagged}", ["Google Sheets", "Data Entry"]), // stop word in the skill tags
        ]);

        var result = await Run();
        Assert.Equal(7, result.Fetched);
        Assert.Equal(1, result.Added);

        var admin = await app.ClientFor(CrmApp.Admin);
        var leads = await Leads(admin);
        var lead = Assert.Single(leads, l => l.Title.Contains(good));
        Assert.DoesNotContain(leads, l => l.Title.Contains(stop) || l.Title.Contains(cheap) || l.Title.Contains(crowded)
                                          || l.Title.Contains(old) || l.Title.Contains(offTopic) || l.Title.Contains(tagged));
        Assert.True(lead.Score >= 60, $"score {lead.Score}");
        Assert.Contains("skills: C# Programming, Next.js", lead.ScoreReasons);
        Assert.Contains("keywords:", lead.ScoreReasons);
        Assert.Equal("100–300 USD", lead.BudgetText);

        // Next run: nothing new, only the bid count moves
        app.Feed.Projects[0] = Listing(good, $"CRM dashboard in Next.js {good}", ["C# Programming", "Next.js"], bids: 12);
        var again = await Run();
        Assert.Equal(0, again.Added);
        Assert.Equal(12, (await Leads(admin)).Single(l => l.Id == lead.Id).BidCount);

        var settings = await (await admin.GetAsync("/api/find-work/settings")).Read<Settings>();
        Assert.NotNull(settings.LastRunAt);
        Assert.Equal("7 checked, 0 new, 0 sent to Telegram", settings.LastRunSummary);
    }

    [Fact]
    public async Task A_failing_platform_is_reported_not_thrown()
    {
        app.Feed.Fail = true;
        try
        {
            var result = await Run();
            Assert.Equal(0, result.Fetched);
            var admin = await app.ClientFor(CrmApp.Admin);
            Assert.Contains("TestFeed", (await (await admin.GetAsync("/api/find-work/settings")).Read<Settings>()).LastError);
        }
        finally { app.Feed.Fail = false; }
    }

    [Fact]
    public async Task Telegram_alert_goes_to_linked_managers_once_for_good_listings()
    {
        await LinkTelegram(CrmApp.Manager, 8101);
        var strong = Id(); var weak = Id();
        app.Feed.Projects.Clear();
        app.Feed.Projects.AddRange([
            Listing(strong, $"Next.js <CRM> & api {strong}", ["C# Programming", ".NET", "Next.js"], bids: 2, max: 2000, description: "dashboard automation"),
            Listing(weak, $"Some C# job {weak}", bids: 35, hoursAgo: 30, max: 100),
        ]);

        var result = await Run();
        Assert.Equal(2, result.Added);
        Assert.Equal(1, result.Notified);
        var message = Assert.Single(app.Telegram.To(8101), m => m.Contains(strong));
        Assert.Contains("New project", message);
        Assert.Contains("Next.js &lt;CRM&gt; &amp; api", message); // listing text is escaped
        Assert.Contains("https://example.com/projects/" + strong, message);
        Assert.DoesNotContain(weak, message);

        await Run();
        Assert.Single(app.Telegram.To(8101), m => m.Contains(strong)); // not sent again

        await app.WithDb(async db => Assert.NotNull((await db.JobLeads.SingleAsync(l => l.ExternalId == strong)).NotifiedAt));
    }

    [Fact]
    public async Task A_listing_becomes_an_order_once_and_can_change_status()
    {
        var id = Id();
        app.Feed.Projects.Clear();
        app.Feed.Projects.Add(Listing(id, $"Access database to web {id}", ["Microsoft Access"], currency: "INR", rate: 0.012m, max: 30000,
            description: "Move our Access app online"));
        await app.WithDb(async db =>
            (await db.LeadSearchSettings.SingleAsync()).Skills += "\nMicrosoft Access");
        await Run();

        var manager = await app.ClientFor(CrmApp.Manager);
        var lead = (await Leads(manager)).Single(l => l.Title.Contains(id));
        Assert.Equal("10,000–30,000 INR (~$360)", lead.BudgetText);

        var res = await manager.PostAsync($"/api/find-work/{lead.Id}/order", null);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var withOrder = await res.Read<Lead>();
        Assert.NotNull(withOrder.ProjectId);
        Assert.Equal(JobLeadStatus.Interesting, withOrder.Status);

        // Twice gives the same order
        var second = await (await manager.PostAsync($"/api/find-work/{lead.Id}/order", null)).Read<Lead>();
        Assert.Equal(withOrder.ProjectId, second.ProjectId);
        await app.WithDb(async db =>
        {
            var p = await db.Projects.SingleAsync(x => x.Id == withOrder.ProjectId);
            Assert.Equal(ProjectStatus.Found, p.Status);
            Assert.Equal("TestFeed", p.Platform);
            Assert.Equal("INR", p.Currency);
            Assert.Equal(10000, p.ClientBudget);
            Assert.Equal(30000, p.ClientBudgetMax);
            Assert.Equal(1, await db.Projects.CountAsync(x => x.ProjectUrl == p.ProjectUrl));
        });

        var applied = await (await manager.PatchJson($"/api/find-work/{lead.Id}", new { status = "Applied" })).Read<Lead>();
        Assert.Equal(JobLeadStatus.Applied, applied.Status);

        await manager.PatchJson($"/api/find-work/{lead.Id}", new { status = "Skipped" });
        Assert.DoesNotContain(await Leads(manager), l => l.Id == lead.Id);
        Assert.Contains(await (await manager.GetAsync("/api/find-work?status=Skipped")).Read<List<Lead>>(), l => l.Id == lead.Id);
    }

    [Fact]
    public async Task Settings_are_validated_and_saved()
    {
        var admin = await app.ClientFor(CrmApp.Admin);
        var s = await (await admin.GetAsync("/api/find-work/settings")).Read<Settings>();
        Assert.Contains("C# Programming", s.Skills);

        var bad = await admin.PutJson("/api/find-work/settings", s with { Skills = " , " });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutJson("/api/find-work/settings", s with { MaxBids = 0 })).StatusCode);

        var saved = await (await admin.PutJson("/api/find-work/settings",
            s with { Keywords = "crm, crm\n  dashboard ", MaxBids = 25, NotifyMinScore = 70 })).Read<Settings>();
        Assert.Equal("crm\ndashboard", saved.Keywords);
        Assert.Equal(25, saved.MaxBids);
        Assert.Equal(70, saved.NotifyMinScore);

        await admin.PutJson("/api/find-work/settings", s); // back to the defaults for the other tests
    }

    [Fact]
    public async Task Viewers_can_look_but_not_change()
    {
        var viewer = await app.ClientFor(CrmApp.Viewer);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync("/api/find-work")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync("/api/find-work/settings")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsync("/api/find-work/run", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PatchJson($"/api/find-work/{Guid.NewGuid()}", new { status = "Applied" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsync($"/api/find-work/{Guid.NewGuid()}/order", null)).StatusCode);
    }

    [Fact]
    public async Task Known_listings_are_scored_again_with_fresh_numbers()
    {
        var id = Id();
        FeedProject With(int bids) => Listing(id, $"CRM dashboard {id}", ["C# Programming"], bids: bids);
        var admin = await app.ClientFor(CrmApp.Admin);
        async Task<Lead> Current() => (await Leads(admin)).Single(l => l.Title.Contains(id));

        app.Feed.Projects.Clear();
        app.Feed.Projects.Add(With(3));
        await Run();
        var first = await Current();
        Assert.Contains("very few bids (3)", first.ScoreReasons);

        app.Feed.Projects[0] = With(30);
        Assert.Equal(1, (await Run()).Updated);
        var crowded = await Current();
        Assert.Contains("many bids (30)", crowded.ScoreReasons);
        Assert.DoesNotContain("very few bids", crowded.ScoreReasons);
        Assert.Equal(first.Score - 21, crowded.Score); // 25 points for ≤5 bids, 4 for >25

        // Three days later it is past the age limit but stays: it only loses the freshness points
        using (var scope = app.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<LeadSearchService>().RunAsync(DateTime.UtcNow.AddDays(3), force: true);
        var older = await Current();
        Assert.Equal(crowded.Score - 10, older.Score);
        Assert.DoesNotContain("fresh", older.ScoreReasons);

        // Over the bid limit: score 0 and the reason, the listing itself is kept
        app.Feed.Projects[0] = With(90);
        await Run();
        var over = await Current();
        Assert.Equal(0, over.Score);
        Assert.Equal("no longer fits: 90 bids (max 40)", over.ScoreReasons);
        Assert.Equal(90, over.BidCount);
    }

    private static LeadVerdict Score(string title, string description, string[]? skills = null) =>
        LeadScorer.Evaluate(Listing(Id(), title, skills ?? ["CRM"], description: description),
            LeadCriteria.From(new LeadSearchSettings()), DateTime.UtcNow);

    [Theory]
    [InlineData("Kazakhstan B2B Sales Representative Needed",
        "The Role: build relationships and close deals. Responsibilities: own the sales cycle. Qualifications: CRM experience is required.")]
    [InlineData("Executive Assistant for Client Relations",
        "The Role: point of contact for clients. Responsibilities: manage calendars. Qualifications: CRM experience is a plus.")]
    [InlineData("US Data Scientists for Hiring",
        "Employment Type: Full-Time / Contract. Key Responsibilities: build dashboards. Who Should Apply? Candidates in the US.")]
    public void Job_vacancies_are_marked_down(string title, string description)
    {
        var v = Score(title, description);
        Assert.True(v.Keep);
        Assert.Contains(v.Reasons, r => r.StartsWith("looks like a job vacancy"));
        var asProject = Score("Build a CRM dashboard", "Build a CRM dashboard for our sales team.");
        Assert.True(v.Score <= asProject.Score - LeadScorer.VacancyPenalty + 10, $"{v.Score} vs {asProject.Score}");
    }

    [Theory]
    [InlineData("Build CRM for Sales Representatives", "Track leads. Responsibilities of each user role are set by the admin.")]
    [InlineData("Job board in Next.js", "Candidates upload a resume or CV, employers post the job description and salary.")]
    public void Projects_about_jobs_are_not_vacancies(string title, string description) =>
        Assert.DoesNotContain(Score(title, description).Reasons, r => r.StartsWith("looks like a job vacancy"));

    [Fact]
    public void Listings_for_companies_only_are_marked_down()
    {
        var v = Score("React Native Audit App - Software Houses Only",
            "We are looking for an established software house (not individual freelancers).", ["React.js"]);
        Assert.Contains($"companies only (−{LeadScorer.CompaniesOnlyPenalty})", v.Reasons);
        Assert.DoesNotContain(Score("React audit app", "Web portal for audits.", ["React.js"]).Reasons, r => r.StartsWith("companies only"));
    }

    [Theory]
    [InlineData("Need a rapid prototype", "api", false)]
    [InlineData("Build a REST API.", "api", true)]
    [InlineData("C# and .NET work", "c#", true)]
    [InlineData("accessible website", "access", false)]
    [InlineData("Next.js dashboard", "next.js", true)]
    public void Keywords_match_whole_words(string text, string word, bool expected) =>
        Assert.Equal(expected, LeadScorer.HasWord(text, word));
}
