using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;
using static SmartCRM.Tests.FakeJobFeed;

namespace SmartCRM.Tests;

/// <summary>Every user sees only their own orders, listings, search settings and job-alert mailbox — an admin too.</summary>
public class PerUserTests(CrmApp app) : IClassFixture<CrmApp>
{
    private record Lead(Guid Id, string Source, string Title, string Url, string BudgetText, int Score, string? ScoreReasons, Guid? ProjectId);
    private record Mailbox(bool Connected, string? Address, bool Enabled, bool HasPassword, bool ServerReady,
        DateTime? LastCheckedAt, string? LastResult, string? LastError);
    private record Reminder(Guid Id, Guid ProjectId);

    private static string Id() => Guid.NewGuid().ToString("N")[..10];

    private async Task<ProjectView> NewOrder(HttpClient client, string title) =>
        await (await client.PostJson("/api/projects", new
        {
            title, currency = "USD", status = "BidSent", agreedPrice = 100,
            responseDeadline = DateTime.UtcNow.AddHours(2), nextContactAt = DateTime.UtcNow.AddHours(1),
        })).Read<ProjectView>();

    [Fact]
    public async Task Orders_are_seen_and_changed_by_their_owner_only()
    {
        var admin = await app.ClientFor(CrmApp.Admin);
        var manager = await app.ClientFor(CrmApp.Manager);
        var title = "Mine " + Id();
        var order = await NewOrder(manager, title);
        await manager.PostJson($"/api/projects/{order.Id}/payments", new { amount = 40, isPrepayment = true });

        // The manager sees it everywhere
        Assert.Contains(await (await manager.GetAsync("/api/projects")).Read<List<ProjectView>>(), p => p.Id == order.Id);
        Assert.Equal(HttpStatusCode.OK, (await manager.GetAsync($"/api/projects/{order.Id}")).StatusCode);
        Assert.Contains(await (await manager.GetAsync("/api/reminders?scope=all")).Read<List<Reminder>>(), r => r.ProjectId == order.Id);
        var mine = await (await manager.GetAsync("/api/reports/income?months=1")).Read<IncomeReportView>();
        Assert.Contains(mine.Payments, p => p.ProjectId == order.Id);

        // The admin sees nothing of it and cannot touch it
        Assert.DoesNotContain(await (await admin.GetAsync("/api/projects")).Read<List<ProjectView>>(), p => p.Id == order.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/projects/{order.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PatchJson($"/api/projects/{order.Id}/status", new { status = "Lost" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostJson($"/api/projects/{order.Id}/log", new { type = "Note", summary = "peek" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostJson($"/api/projects/{order.Id}/payments", new { amount = 5 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"/api/projects/{order.Id}/timer/start", null)).StatusCode);
        Assert.DoesNotContain(await (await admin.GetAsync("/api/reminders?scope=all")).Read<List<Reminder>>(), r => r.ProjectId == order.Id);
        var reminder = (await (await manager.GetAsync("/api/reminders?scope=all")).Read<List<Reminder>>()).First(r => r.ProjectId == order.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"/api/reminders/{reminder.Id}/read", null)).StatusCode);
        var theirs = await (await admin.GetAsync("/api/reports/income?months=1")).Read<IncomeReportView>();
        Assert.DoesNotContain(theirs.Payments, p => p.ProjectId == order.Id);
        var agenda = await (await admin.GetAsync($"/api/projects/agenda?until={DateTime.UtcNow.AddDays(2):O}")).Read<AgendaView>();
        Assert.DoesNotContain(agenda.Overdue.Concat(agenda.Today), i => i.ProjectId == order.Id);
        var insights = await (await admin.GetAsync("/api/projects/insights")).Read<InsightsView>();
        var managerInsights = await (await manager.GetAsync("/api/projects/insights")).Read<InsightsView>();
        Assert.True(managerInsights.TotalProjects >= 1);
        Assert.Equal(await Count(CrmApp.Admin), insights.TotalProjects);

        // Nor can a task be tied to it, and a task tied to it is hidden
        Assert.Equal(HttpStatusCode.BadRequest,
            (await admin.PostJson("/api/tasks", new { title = "Spy", priority = "Low", relatedProjectId = order.Id })).StatusCode);
        var task = await (await manager.PostJson("/api/tasks", new { title = "Call " + Id(), priority = "Low", relatedProjectId = order.Id })).Read<TaskView>();
        Assert.DoesNotContain(await (await admin.GetAsync("/api/tasks")).Read<List<TaskView>>(), t => t.Id == task.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/tasks/{task.Id}")).StatusCode);
        Assert.Contains(await (await manager.GetAsync("/api/tasks")).Read<List<TaskView>>(), t => t.Id == task.Id);

        // The digest is built per user
        using var scope = app.Services.CreateScope();
        var digest = scope.ServiceProvider.GetRequiredService<DigestService>();
        var forAdmin = await digest.BuildAsync(await app.UserId(CrmApp.Admin), DateTime.UtcNow.AddHours(3)) ?? "";
        var forManager = await digest.BuildAsync(await app.UserId(CrmApp.Manager), DateTime.UtcNow.AddHours(3)) ?? "";
        Assert.DoesNotContain(title, forAdmin);
        Assert.Contains(title, forManager);
    }

    private async Task<int> Count(string email)
    {
        var id = await app.UserId(email);
        var n = 0;
        await app.WithDb(async db => n = await db.Projects.CountAsync(p => p.OwnerId == id));
        return n;
    }

    [Fact]
    public async Task Listings_and_settings_belong_to_one_user()
    {
        using (var scope = app.Services.CreateScope())
        {
            var search = scope.ServiceProvider.GetRequiredService<LeadSearchService>();
            await search.GetSettingsAsync(await app.UserId(CrmApp.Admin));
        }
        var admin = await app.ClientFor(CrmApp.Admin);
        var manager = await app.ClientFor(CrmApp.Manager);
        var id = Id();
        app.Feed.Projects.Clear();
        app.Feed.Projects.Add(Listing(id, $"CRM dashboard {id}", ["C# Programming"]));

        // The manager's own search: only the manager gets the listing
        Assert.Equal(HttpStatusCode.OK, (await manager.PostAsync("/api/find-work/run", null)).StatusCode);
        var lead = Assert.Single(await (await manager.GetAsync($"/api/find-work?search={id}")).Read<List<Lead>>());
        Assert.Empty(await (await admin.GetAsync($"/api/find-work?search={id}")).Read<List<Lead>>());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PatchJson($"/api/find-work/{lead.Id}", new { status = "Skipped" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"/api/find-work/{lead.Id}/order", null)).StatusCode);

        // The same listing found by the admin's search is the admin's own copy, scored by the admin's settings
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync("/api/find-work/run", null)).StatusCode);
        var adminLead = Assert.Single(await (await admin.GetAsync($"/api/find-work?search={id}")).Read<List<Lead>>());
        Assert.NotEqual(lead.Id, adminLead.Id);

        // An order made from a listing is the maker's
        var made = await (await manager.PostAsync($"/api/find-work/{lead.Id}/order", null)).Read<Lead>();
        Assert.Equal(HttpStatusCode.OK, (await manager.GetAsync($"/api/projects/{made.ProjectId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/projects/{made.ProjectId}")).StatusCode);

        // Settings are per user
        var mine = await (await manager.GetAsync("/api/find-work/settings")).Read<Dictionary<string, object>>();
        var changed = new Dictionary<string, object>(mine) { ["keywords"] = "only-the-manager-" + id };
        Assert.Equal(HttpStatusCode.OK, (await manager.PutJson("/api/find-work/settings", changed)).StatusCode);
        var adminSettings = await (await admin.GetAsync("/api/find-work/settings")).Read<Dictionary<string, object>>();
        Assert.DoesNotContain("only-the-manager-", adminSettings["keywords"].ToString());
    }

    private static MailItem Email(long uid, string from, string html, DateTime? date = null) =>
        new(uid, from, "New jobs for you", date ?? DateTime.UtcNow, html, null);

    [Fact]
    public async Task The_mailbox_is_saved_encrypted_and_read_for_its_owner_only()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var admin = await app.ClientFor(CrmApp.Admin);
        app.Mailbox.Password = "abcdefghijklmnop";
        var id = Id();
        app.Mailbox.Emails.Clear();
        app.Mailbox.Emails.AddRange([
            Email(10, "noreply@peopleperhour.com", $"""
                <p>Projects matching your search</p>
                <a href="https://www.peopleperhour.com/freelance-jobs/technology-programming/crm-dashboard-{id}-4412345?utm_source=email">CRM dashboard in Next.js {id}</a>
                <div>Fixed price: £300. Build a C# api and a small dashboard.</div>
                <a href="https://www.peopleperhour.com/freelance-jobs/technology-programming/crm-dashboard-{id}-4412345">View job</a>
                <a href="https://www.peopleperhour.com/help">Help</a>
                """),
            Email(11, "someone@example.com", $"""<a href="https://www.peopleperhour.com/freelance-jobs/x/crm-spoof-{id}-1">CRM spoof {id}</a>"""),
        ]);

        Assert.True((await (await manager.GetAsync("/api/find-work/mailbox")).Read<Mailbox>()).ServerReady);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await manager.PutJson("/api/find-work/mailbox", new { address = "not an address", appPassword = "x", enabled = true })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await manager.PutJson("/api/find-work/mailbox", new { address = "jobs@gmail.com", appPassword = "", enabled = true })).StatusCode);

        var res = await manager.PutJson("/api/find-work/mailbox", new { address = "jobs@gmail.com", appPassword = "abcd efgh ijkl mnop", enabled = true });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var body = await res.Content.ReadAsStringAsync();
        Assert.DoesNotContain("abcd", body); // the password never comes back
        var saved = await res.Read<Mailbox>();
        Assert.True(saved.Connected && saved.HasPassword);

        var managerId = await app.UserId(CrmApp.Manager);
        await app.WithDb(async db =>
        {
            var box = await db.JobMailboxes.SingleAsync(b => b.UserId == managerId);
            Assert.DoesNotContain("abcdefghijklmnop", box.PasswordCipher);
            Assert.Equal("abcdefghijklmnop", new SecretBox(app.Services.GetRequiredService<IConfiguration>()).Decrypt(box.PasswordCipher));
        });

        // Others see no mailbox
        Assert.False((await (await admin.GetAsync("/api/find-work/mailbox")).Read<Mailbox>()).Connected);

        var checkedBox = await (await manager.PostAsync("/api/find-work/mailbox/check", null)).Read<Mailbox>();
        Assert.Null(checkedBox.LastError);
        Assert.Equal("1 new emails from platforms, 1 listings read", checkedBox.LastResult);
        Assert.Equal("abcdefghijklmnop", app.Mailbox.Calls[^1].Password);

        var lead = Assert.Single(await (await manager.GetAsync($"/api/find-work?search={id}")).Read<List<Lead>>());
        Assert.Equal("PeoplePerHour", lead.Source);
        Assert.Equal($"CRM dashboard in Next.js {id}", lead.Title);
        Assert.Equal($"https://www.peopleperhour.com/freelance-jobs/technology-programming/crm-dashboard-{id}-4412345", lead.Url);
        Assert.Equal("300 GBP (~$381)", lead.BudgetText);
        Assert.Contains("skills: C# Programming", lead.ScoreReasons); // named in the text: the email has no tags
        Assert.Empty(await (await admin.GetAsync($"/api/find-work?search={id}")).Read<List<Lead>>());

        // The next look starts after the last email: nothing twice
        await manager.PostAsync("/api/find-work/mailbox/check", null);
        Assert.Equal(11, app.Mailbox.Calls[^1].AfterUid);
        Assert.Single(await (await manager.GetAsync($"/api/find-work?search={id}")).Read<List<Lead>>());

        // A mailbox last read by an older reader is read again from the date — even if an older server moved
        // LastUid on meanwhile — and the listing is not doubled
        await app.WithDb(async db =>
        {
            var box = await db.JobMailboxes.SingleAsync(b => b.UserId == managerId);
            Assert.Equal(JobMailService.ReaderVersion, box.ReaderVersion);
            box.ReaderVersion = 1;
            await db.SaveChangesAsync();
        });
        var reread = await (await manager.PostAsync("/api/find-work/mailbox/check", null)).Read<Mailbox>();
        Assert.Null(app.Mailbox.Calls[^1].AfterUid);
        Assert.Equal("1 new emails from platforms, 1 listings read", reread.LastResult);
        Assert.Single(await (await manager.GetAsync($"/api/find-work?search={id}")).Read<List<Lead>>());
        await manager.PostAsync("/api/find-work/mailbox/check", null);
        Assert.Equal(11, app.Mailbox.Calls[^1].AfterUid);

        // A refused password is shown, not thrown
        app.Mailbox.Password = "changed-on-google";
        var refused = await (await manager.PostAsync("/api/find-work/mailbox/check", null)).Read<Mailbox>();
        Assert.Equal("the mailbox did not accept the address and app password", refused.LastError);
        var settings = await (await manager.GetAsync("/api/find-work/settings")).Read<Dictionary<string, object>>();
        Assert.Contains("Mail: the mailbox did not accept", settings["lastError"].ToString());

        // A new address needs its own password; disconnecting deletes it
        Assert.Equal(HttpStatusCode.BadRequest,
            (await manager.PutJson("/api/find-work/mailbox", new { address = "other@gmail.com", appPassword = "", enabled = true })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await manager.DeleteAsync("/api/find-work/mailbox")).StatusCode);
        Assert.False((await (await manager.GetAsync("/api/find-work/mailbox")).Read<Mailbox>()).Connected);
        await app.WithDb(async db => Assert.False(await db.JobMailboxes.AnyAsync(b => b.UserId == managerId)));
    }

    [Fact]
    public async Task Viewers_cannot_connect_a_mailbox()
    {
        var viewer = await app.ClientFor(CrmApp.Viewer);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await viewer.PutJson("/api/find-work/mailbox", new { address = "v@gmail.com", appPassword = "x", enabled = true })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsync("/api/find-work/mailbox/check", null)).StatusCode);
    }

    [Fact]
    public void Job_emails_are_read_by_platform()
    {
        // Guru: the link text names the job; the budget is read from the text after it
        var guru = JobMailParser.Parse(new MailItem(1, "Guru <jobs@guru.com>".Split('<')[1].TrimEnd('>'), "Job Matches", DateTime.UtcNow,
            """<a href="https://www.guru.com/work/detail/2123456?SearchUrl=x">Build a CRM in ASP.NET</a><p>Budget: $500 - $1,000</p>""", null));
        var g = Assert.Single(guru);
        Assert.Equal(("Guru", "2123456", "Build a CRM in ASP.NET"), (g.Source, g.ExternalId, g.Title));
        Assert.Equal(("fixed", 500m, 1000m, "USD"), (g.BudgetType, g.BudgetMin, g.BudgetMax, g.Currency));
        Assert.True(g.SkillsFromText);

        // Upwork: an hourly rate; a link with no useful text takes its title from the address
        var upwork = Assert.Single(JobMailParser.Parse(new MailItem(2, "donotreply@upwork.com", "", DateTime.UtcNow,
            """<a href="https://www.upwork.com/jobs/Next-js-admin-panel_~01abcdef1234567890/">View job</a> Hourly: $25-$40/hr""", null)));
        Assert.Equal(("~01abcdef1234567890", "Next js admin panel", "hourly", 40m), (upwork.ExternalId, upwork.Title, upwork.BudgetType, upwork.BudgetMax));

        // Plain text: the line above the link is the title
        var text = Assert.Single(JobMailParser.Parse(new MailItem(3, "noreply@peopleperhour.com", "", DateTime.UtcNow, null,
            "Google Sheets automation script\nhttps://www.peopleperhour.com/freelance-jobs/sheets-script-4400001\n")));
        Assert.Equal(("4400001", "Google Sheets automation script"), (text.ExternalId, text.Title));

        // PeoplePerHour's real alert: links go through its tracking redirect, the budget follows the button, a footer follows
        const string track = "https://mailtrack.peopleperhour.com/CL0/";
        const string tail = "/1/010001a24ef2cd5c-971f2528-000000/vCAB0gYjepqR6Kg=452";
        string Job(string slug, string anchor = "") =>
            $"{track}https:%2F%2Fwww.peopleperhour.com%2Ffreelance-jobs%2Ftechnology-programming%2F{slug}%3Futm_source=Jobs%252BSaved%26ref=email{anchor}{tail}";
        var pph = JobMailParser.Parse(new MailItem(5, "info@peopleperhour.com", "Michael 2 New projects match your search results", DateTime.UtcNow,
            $"""
            <p>2 projects matching your saved searches</p>
            <a href="{track}https:%2F%2Fwww.peopleperhour.com%2Ffreelance-web-jobs%23sid=1152687{tail}">Edit</a>
            <a href="{Job("website-development%2Fportofolio-tracking-website-4533827")}">Portofolio tracking website (#4533827)</a>
            <p>I need someone that is able to develop a platform tracking passive income.</p>
            <a href="{Job("website-development%2Fportofolio-tracking-website-4533827", "%23send-proposal")}">SEND PROPOSAL</a> BUDGET: &euro;100
            <a href="{Job("erp-crm-development%2Fgohighlevel-expert-real-estate-crm-4533806")}">GoHighLevel expert: real estate CRM (#4533806)</a>
            <p>Real estate developer needs a CRM with the WhatsApp API.</p>
            <a href="{Job("erp-crm-development%2Fgohighlevel-expert-real-estate-crm-4533806")}">SEND PROPOSAL</a> BUDGET: $1.0k
            <a href="{track}https:%2F%2Fwww.peopleperhour.com%2Fsaved-search%2Fsearch%3Fid=1152687{tail}">Check out the rest »</a>
            <p>Privacy Policy © 2007 - 2026 PeoplePerHour All rights reserved</p>
            """, null));
        Assert.Equal(2, pph.Count);
        Assert.Equal(("4533827", "Portofolio tracking website", 100m, "EUR"), (pph[0].ExternalId, pph[0].Title, pph[0].BudgetMax, pph[0].Currency));
        Assert.Equal("https://www.peopleperhour.com/freelance-jobs/technology-programming/website-development/portofolio-tracking-website-4533827", pph[0].Url);
        Assert.Equal(("4533806", "GoHighLevel expert: real estate CRM", 1000m, "USD"), (pph[1].ExternalId, pph[1].Title, pph[1].BudgetMax, pph[1].Currency));
        Assert.DoesNotContain("Privacy", pph[1].Description);
        Assert.DoesNotContain("SEND PROPOSAL", pph[1].Description);

        // A programming job whose short text names no search skill or keyword is kept, with fewer points;
        // the same job outside programming is still dropped
        Assert.True(pph[0].ProgrammingCategory);
        var criteria = new LeadCriteria(["C# Programming"], ["crm"], ["data entry"], 80, 15, 1000, 48);
        var kept = LeadScorer.Evaluate(pph[0], criteria, DateTime.UtcNow);
        Assert.True(kept.Keep);
        Assert.Contains("programming category; no skill or keyword in the text", kept.Reasons);
        Assert.True(kept.Score < LeadScorer.Evaluate(pph[1], criteria, DateTime.UtcNow).Score);
        Assert.Equal("no matching skill or keyword",
            LeadScorer.Evaluate(pph[0] with { ProgrammingCategory = false }, criteria, DateTime.UtcNow).DropReason);
        Assert.False(LeadScorer.Evaluate(pph[0] with { Title = "Data entry for a website" }, criteria, DateTime.UtcNow).Keep);

        // Account notices and other senders give nothing
        Assert.Empty(JobMailParser.Parse(new MailItem(4, "noreply@peopleperhour.com", "Activate your account", DateTime.UtcNow,
            """<a href="https://www.peopleperhour.com/site/activate?code=1">Activate</a>""", null)));
        Assert.Null(JobMailParser.SourceOf("friend@gmail.com"));
        Assert.Null(JobMailParser.SourceOf("x@notguru.com"));
        Assert.Equal("Guru", JobMailParser.SourceOf("alerts@mail.guru.com"));
        Assert.Equal("imap.gmail.com", ImapMailboxReader.HostFor("Name.Jobs@Gmail.com"));
    }

    [Fact]
    public void Passwords_are_encrypted_with_the_server_key()
    {
        var key = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        SecretBox Box(string? k) => new(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { [SecretBox.KeyVariable] = k }).Build());

        var box = Box(key);
        var a = box.Encrypt("secret pass");
        var b = box.Encrypt("secret pass");
        Assert.NotEqual(a, b); // a fresh nonce every time
        Assert.Equal("secret pass", box.Decrypt(a));
        Assert.Null(Box(Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32))).Decrypt(a)); // another key
        Assert.False(Box(null).IsConfigured);
        Assert.False(Box("too-short").IsConfigured);
        Assert.Null(Box(null).Decrypt(a));
    }
}
