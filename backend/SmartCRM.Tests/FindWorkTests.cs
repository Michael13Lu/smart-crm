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
    private record Lead(Guid Id, string Title, string BudgetText, int? BidCount, int Score, string? ScoreReasons, JobLeadStatus Status, Guid? ProjectId,
        ListingState? ListingState = null);
    private record Settings(bool Enabled, string Skills, string Keywords, string StopWords, decimal MinBudgetUsd, decimal MinHourlyUsd,
        int MaxBids, int MaxAgeHours, bool NotifyTelegram, int NotifyMinScore, DateTime? LastRunAt, string? LastRunSummary, string? LastError);
    private record Link(string Url, string Code);

    private static string Id() => Guid.NewGuid().ToString("N")[..10];

    /// <summary>One search for one user (the admin unless named); their settings are made first, as on a first visit.</summary>
    private async Task<LeadSearchRunResult> Run(string email = CrmApp.Admin)
    {
        var userId = await Ensure(email);
        using var scope = app.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<LeadSearchService>().RunAsync(DateTime.UtcNow, force: true, userId: userId);
    }

    private async Task<string> Ensure(string email)
    {
        var userId = await app.UserId(email);
        using var scope = app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<LeadSearchService>().GetSettingsAsync(userId);
        return userId;
    }

    [Fact]
    public async Task A_platform_is_not_asked_more_often_than_it_allows()
    {
        // A feed of its own, so other tests' runs do not move its clock
        await Ensure(CrmApp.Admin);
        using var scope = app.Services.CreateScope();
        var feed = new FakeJobFeed { Source = "Slow" + Id(), Every = TimeSpan.FromHours(1) };
        var search = ActivatorUtilities.CreateInstance<LeadSearchService>(scope.ServiceProvider, (IEnumerable<IJobFeed>)new List<IJobFeed> { feed });
        var t0 = DateTime.UtcNow;

        await search.RunAsync(t0, force: true);
        await search.RunAsync(t0.AddMinutes(15), force: true);
        Assert.Equal(1, feed.Fetches);
        await search.RunAsync(t0.AddMinutes(61), force: true);
        Assert.Equal(2, feed.Fetches);
    }

    [Fact]
    public async Task Job_board_listings_have_no_bid_count_and_sort_last_by_bids()
    {
        var board = Id(); var market = Id();
        app.Feed.Projects.Clear();
        app.Feed.Projects.AddRange([
            Listing(board, $"Contract React developer {board}", ["React.js"], max: null) with { BidCount = null, IsJobAd = true },
            Listing(market, $"React dashboard {market}", ["React.js"], bids: 30),
        ]);
        await Run();

        var admin = await app.ClientFor(CrmApp.Admin);
        var leads = await (await admin.GetAsync("/api/find-work?sort=bids&search=React")).Read<List<Lead>>();
        var a = leads.FindIndex(l => l.Title.Contains(market)); var b = leads.FindIndex(l => l.Title.Contains(board));
        Assert.True(a >= 0 && b > a, $"market {a}, board {b}");
        var lead = leads[b];
        Assert.Null(lead.BidCount);
        Assert.Equal("budget not stated", lead.BudgetText);
        Assert.Contains("bids not shown", lead.ScoreReasons);
        Assert.Contains("contract job at a company", lead.ScoreReasons);

        var sources = await (await admin.GetAsync("/api/find-work/sources")).Read<List<string>>();
        Assert.Contains("TestFeed", sources);
        Assert.Empty(await (await admin.GetAsync($"/api/find-work?source=Nowhere&search={board}")).Read<List<Lead>>());
        Assert.Single(await (await admin.GetAsync($"/api/find-work?source=TestFeed&search={board}")).Read<List<Lead>>());
    }

    [Fact]
    public void Job_board_ads_are_not_vacancies_unless_the_title_names_a_non_software_role()
    {
        var c = LeadCriteria.From(new LeadSearchSettings());
        var text = "The Role: build our CRM. Responsibilities: own the API. Qualifications: 5 years. Full-time hours, contract.";
        var dev = LeadScorer.Evaluate(Listing(Id(), "Contract .NET Developer", ["CRM"], description: text) with { BidCount = null, IsJobAd = true }, c, DateTime.UtcNow);
        Assert.DoesNotContain(dev.Reasons, r => r.StartsWith("looks like a job vacancy"));
        var sales = LeadScorer.Evaluate(Listing(Id(), "Contract Sales Representative", ["CRM"], description: text) with { BidCount = null, IsJobAd = true }, c, DateTime.UtcNow);
        Assert.Contains(sales.Reasons, r => r.StartsWith("looks like a job vacancy"));
        // On a marketplace the same text still reads as a job ad
        var market = LeadScorer.Evaluate(Listing(Id(), "Contract .NET Developer", ["CRM"], description: text), c, DateTime.UtcNow);
        Assert.Contains(market.Reasons, r => r.StartsWith("looks like a job vacancy"));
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
    public async Task Telegram_alert_goes_to_the_user_once_for_good_listings()
    {
        await LinkTelegram(CrmApp.Manager, 8101);
        var strong = Id(); var weak = Id();
        app.Feed.Projects.Clear();
        app.Feed.Projects.AddRange([
            Listing(strong, $"Next.js <CRM> & api {strong}", ["C# Programming", ".NET", "Next.js"], bids: 2, max: 2000, description: "dashboard automation"),
            Listing(weak, $"Some C# job {weak}", bids: 35, hoursAgo: 30, max: 100),
        ]);

        var result = await Run(CrmApp.Manager);
        Assert.Equal(2, result.Added);
        Assert.Equal(1, result.Notified);
        var message = Assert.Single(app.Telegram.To(8101), m => m.Contains(strong));
        Assert.Contains("New project", message);
        Assert.Contains("Next.js &lt;CRM&gt; &amp; api", message); // listing text is escaped
        Assert.Contains("https://example.com/projects/" + strong, message);
        Assert.DoesNotContain(weak, message);

        await Run(CrmApp.Manager);
        Assert.Single(app.Telegram.To(8101), m => m.Contains(strong)); // not sent again

        await app.WithDb(async db => Assert.NotNull((await db.JobLeads.SingleAsync(l => l.ExternalId == strong)).NotifiedAt));

        // The admin's own search alerts the admin, not the manager
        await LinkTelegram(CrmApp.Admin, 8102);
        await Run();
        Assert.Single(app.Telegram.To(8101), m => m.Contains(strong));
        Assert.Single(app.Telegram.To(8102), m => m.Contains(strong));
    }

    [Fact]
    public async Task A_listing_becomes_an_order_once_and_can_change_status()
    {
        var id = Id();
        app.Feed.Projects.Clear();
        app.Feed.Projects.Add(Listing(id, $"Access database to web {id}", ["Microsoft Access"], currency: "INR", rate: 0.012m, max: 30000,
            description: "Move our Access app online"));
        var managerId = await Ensure(CrmApp.Manager);
        await app.WithDb(async db =>
            (await db.LeadSearchSettings.SingleAsync(s => s.UserId == managerId)).Skills += "\nMicrosoft Access");
        await Run(CrmApp.Manager);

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
    public void A_freelancer_advertising_their_services_is_marked_down()
    {
        var c = LeadCriteria.From(new LeadSearchSettings());
        const string ad = "We help small businesses get more inquiries online. Websites built from scratch, AI automation. "
                          + "We look at your current website for free. Clear fixed prices, no hidden costs.";
        var post = LeadScorer.Evaluate(Listing(Id(), "Modern Websites & AI Automation", ["C# Programming"], description: ad), c, DateTime.UtcNow);
        Assert.Contains(post.Reasons, r => r.StartsWith("reads like someone advertising their services")
                                           && r.EndsWith($"(−{LeadScorer.ServiceAdPenalty})"));

        // An agency looking for resellers rather than for a developer
        var agency = LeadScorer.Evaluate(Listing(Id(), "Agencies looking for affordable software development", ["C# Programming"],
            description: "We provide custom web apps. Please contact us only if you already have ready clients."), c, DateTime.UtcNow);
        Assert.Contains(agency.Reasons, r => r.StartsWith("reads like someone advertising their services"));

        // A client naming "our services" once is still a client
        var order = LeadScorer.Evaluate(Listing(Id(), "Booking page for our salon", ["C# Programming"],
            description: "We need a booking page that lists our services and prices. We provide the texts."), c, DateTime.UtcNow);
        Assert.DoesNotContain(order.Reasons, r => r.StartsWith("reads like someone advertising"));

        // A company introducing itself on a job board is normal there
        var job = LeadScorer.Evaluate(Listing(Id(), "Contract .NET Developer", ["C# Programming"], description: ad) with { BidCount = null, IsJobAd = true },
            c, DateTime.UtcNow);
        Assert.DoesNotContain(job.Reasons, r => r.StartsWith("reads like someone advertising"));
    }

    [Fact]
    public async Task A_followed_listing_taken_down_on_the_platform_marks_its_order_and_tells_the_user()
    {
        await LinkTelegram(CrmApp.Manager, 8103);
        var gone = Id(); var closed = Id(); var open = Id(); var ignored = Id();
        app.Feed.Projects.Clear();
        app.Feed.Projects.AddRange([
            Listing(gone, $"Website for a bakery {gone}", bids: 30),
            Listing(closed, $"Invoice tool {closed}", bids: 30),
            Listing(open, $"Booking api {open}", bids: 30),
            Listing(ignored, $"Not followed {ignored}", bids: 30),
        ]);
        await Run(CrmApp.Manager);
        var manager = await app.ClientFor(CrmApp.Manager);
        var leads = await Leads(manager);
        Lead Of(string id) => leads.Single(l => l.Title.Contains(id));

        // An order waiting for the client, a listing marked interesting, an applied one; the fourth is not followed
        var order = (await (await manager.PostAsync($"/api/find-work/{Of(gone).Id}/order", null)).Read<Lead>()).ProjectId;
        await manager.PatchJson($"/api/find-work/{Of(closed).Id}", new { status = "Interesting" });
        await manager.PatchJson($"/api/find-work/{Of(open).Id}", new { status = "Applied" });

        app.Feed.States[gone] = ListingState.Removed;
        app.Feed.States[closed] = ListingState.Closed;
        app.Feed.States[ignored] = ListingState.Removed;
        try
        {
            await Run(CrmApp.Manager);
            leads = await Leads(manager);
            Assert.Equal(ListingState.Removed, Of(gone).ListingState);
            Assert.Equal(ListingState.Closed, Of(closed).ListingState);
            Assert.Equal(ListingState.Open, Of(open).ListingState);
            Assert.Null(Of(ignored).ListingState);

            await app.WithDb(async db =>
            {
                var p = await db.Projects.Include(x => x.LogEntries).SingleAsync(x => x.Id == order);
                Assert.Equal(ProjectStatus.Found, p.Status); // the user decides; nothing is closed for them
                Assert.StartsWith("The listing is gone from TestFeed", p.NextAction);
                Assert.Contains(p.LogEntries, e => e.Type == LogEntryType.Note && e.Summary.StartsWith("The listing was removed from TestFeed"));
            });

            // Only the order's listing is news worth a message, and only once
            var message = Assert.Single(app.Telegram.To(8103), m => m.Contains(gone));
            Assert.Contains("Listing removed", message);
            Assert.DoesNotContain(closed, message);
            await Run(CrmApp.Manager);
            Assert.Single(app.Telegram.To(8103), m => m.Contains(gone));
        }
        finally { app.Feed.States.Clear(); }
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

    [Fact]
    public async Task Found_listings_can_be_searched()
    {
        var tag = Id(); var a = Id(); var b = Id(); var c = Id();
        app.Feed.Projects.Clear();
        app.Feed.Projects.AddRange([
            Listing(a, $"CRM dashboard {tag} {a}", ["C# Programming"], description: "Laravel admin with 50% done"),
            Listing(b, $"Next.js shop {tag} {b}", ["Next.js"], description: "Stripe checkout"),
            Listing(c, $"C# report {tag} {c}", ["C# Programming"], description: "my_app export"),
        ]);
        await Run();
        var admin = await app.ClientFor(CrmApp.Admin);
        async Task<List<string>> Find(string search, string? status = null) =>
            (await (await admin.GetAsync($"/api/find-work?search={Uri.EscapeDataString(search)}"
                                         + (status is null ? "" : $"&status={status}"))).Read<List<Lead>>())
            .Select(l => l.Title).ToList();

        Assert.Equal(3, (await Find(tag)).Count);
        Assert.Single(await Find($"{tag} laravel"), t => t.Contains(a));          // description, any case
        Assert.Single(await Find($"{tag} next.js"), t => t.Contains(b));          // skills
        Assert.Empty(await Find($"{tag} laravel stripe"));                        // every word must match
        Assert.Single(await Find($"{tag} 50%"), t => t.Contains(a));
        Assert.Empty(await Find($"{tag} 5%e"));                                   // % is not a wildcard ("50% done")
        Assert.Single(await Find($"{tag} my_app"), t => t.Contains(c));
        Assert.Empty(await Find($"{tag} e_p"));                                   // _ is not a wildcard ("export")
        Assert.Empty(await Find(tag, "Applied"));                                 // within the chosen tab
    }

    [Fact]
    public async Task Found_listings_can_be_sorted()
    {
        var tag = Id(); var a = Id(); var b = Id(); var c = Id(); var d = Id();
        app.Feed.Projects.Clear();
        app.Feed.Projects.AddRange([
            Listing(a, $"CRM dashboard {tag} {a}", bids: 30, max: 300, hoursAgo: 5),
            Listing(b, $"CRM dashboard api {tag} {b}", bids: 2, max: 2000, hoursAgo: 1),
            Listing(c, $"CRM {tag} {c}", bids: 10, max: 900, hoursAgo: 10),
            Listing(d, $"CRM hourly {tag} {d}", bids: 1, max: 40, hoursAgo: 20, type: "hourly"),
        ]);
        await Run();
        var admin = await app.ClientFor(CrmApp.Admin);
        async Task<string> Order(string sort)
        {
            var list = await (await admin.GetAsync($"/api/find-work?search={tag}&sort={sort}")).Read<List<Lead>>();
            return string.Concat(list.Select(l => l.Title.EndsWith(a) ? "a" : l.Title.EndsWith(b) ? "b" : l.Title.EndsWith(c) ? "c" : "d"));
        }

        Assert.Equal("bacd", await Order("posted"));
        Assert.Equal("dbca", await Order("bids"));
        Assert.Equal("bcad", await Order("budget")); // fixed by size, the hourly one last
        var byScore = await (await admin.GetAsync($"/api/find-work?search={tag}&sort=score")).Read<List<Lead>>();
        Assert.Equal(byScore.Select(l => l.Score).OrderByDescending(x => x), byScore.Select(l => l.Score));
        Assert.Equal(4, (await Order("nonsense")).Length); // unknown sort: the default order
    }

    [Theory]
    [InlineData(3, 25, "very few bids (3)")]
    [InlineData(30, 4, "many bids (30)")]
    [InlineData(60, -10, "too many bids (60, −10)")]
    [InlineData(113, -25, "too many bids (113, −25)")]
    [InlineData(223, -40, "too many bids (223, −40)")]
    public void More_bids_take_points_away(int bids, int points, string reason)
    {
        var criteria = LeadCriteria.From(new LeadSearchSettings { MaxBids = 1000 });
        LeadVerdict With(int n) => LeadScorer.Evaluate(
            Listing("x", "CRM dashboard", ["C# Programming"], bids: n, hoursAgo: 20), criteria, DateTime.UtcNow);
        var v = With(bids);
        Assert.Contains(reason, v.Reasons);
        // Against the same listing with 30 bids (4 points); far from 0 and 100, so no clamping
        Assert.Equal(With(30).Score + points - 4, v.Score);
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
    [InlineData("Hindi Customer Support Representative",
        "I need a fluent Hindi speaker to take incoming phone calls and log them in our CRM.")]
    [InlineData("Remote Appointment Setter (English)", "Book meetings for our agency and keep the CRM up to date.")]
    [InlineData("Part-time Bookkeeper Needed", "Reconcile invoices every month and keep our CRM records clean.")]
    [InlineData("Live Chat Agent - Night Shift", "Answer customers on chat and log tickets in our CRM.")]
    [InlineData("Social Media Manager for a Dental Clinic", "Post three times a week and track leads in the CRM.")]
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
    [InlineData("Customer Support Chatbot for our shop", "A bot that answers customer questions from our CRM.")]
    [InlineData("Sales Representative Dashboard", "Show each sales representative their deals.")]
    [InlineData("Appointment Setter Booking App", "Clients pick a free slot, the CRM gets the booking.")]
    [InlineData("Bookkeeper Dashboard for invoices", "One page with open invoices from our CRM.")]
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
