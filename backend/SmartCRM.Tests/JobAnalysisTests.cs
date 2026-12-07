using System.Net;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;

namespace SmartCRM.Tests;

/// <summary>"Check the order": a language model reads a listing on the user's click; only the owner may ask.</summary>
public class JobAnalysisTests(CrmApp app) : IClassFixture<CrmApp>
{
    private record Analysis(string Verdict, int Realism, int ConflictRisk, string Summary, string FairPrice,
        List<string> Scope, List<string> RedFlags, List<string> HiddenRequirements, string Advice);
    private record Lead(Guid Id, string? FullText, Analysis? Analysis, DateTime? AnalyzedAt);
    private record Error(string Message);

    private async Task<Guid> NewLead(string email)
    {
        var userId = await app.UserId(email);
        var lead = new JobLead
        {
            UserId = userId, Source = "PeoplePerHour", ExternalId = Guid.NewGuid().ToString("N")[..12],
            Url = "https://www.peopleperhour.com/freelance-jobs/technology-programming/website-development/portfolio-4533827",
            Title = "Portfolio tracking website", Description = "I need a platform tracking passive income…",
            BudgetType = "fixed", BudgetMax = 100, Currency = "EUR", BudgetUsd = 108, PostedAt = DateTime.UtcNow.AddHours(-3),
        };
        await app.WithDb(async db => { db.JobLeads.Add(lead); await db.SaveChangesAsync(); });
        return lead.Id;
    }

    [Fact]
    public async Task The_owner_checks_a_listing_with_the_pasted_text_and_the_answer_is_kept()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var id = await NewLead(CrmApp.Manager);
        app.Analyzer.Failure = null;

        // Without pasted text the model gets the alert's short text
        var first = await (await manager.PostJson($"/api/find-work/{id}/analyze", new { fullText = "" })).Read<Lead>();
        Assert.Equal("careful", first.Analysis!.Verdict);
        Assert.Null(app.Analyzer.Calls[^1].FullText);
        Assert.Equal("I need a platform tracking passive income…", app.Analyzer.Calls[^1].ShortText);
        Assert.Equal("100 EUR (~$108)", app.Analyzer.Calls[^1].BudgetText);
        Assert.NotEmpty(app.Analyzer.Calls[^1].UserSkills); // the user's own search skills, to judge the fit

        // With the full text from the page: kept on the listing and given to the model
        const string page = "Portofolio tracking website. Dividends calendar, tax optimisation, paid plans. Start your proposal with ORANGE. No negotiation.";
        var res = await manager.PostJson($"/api/find-work/{id}/analyze", new { fullText = page });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var lead = await res.Read<Lead>();
        Assert.Equal(page, lead.FullText);
        Assert.Equal(page, app.Analyzer.Calls[^1].FullText);
        Assert.Equal(("skip", 5, 90), (lead.Analysis!.Verdict, lead.Analysis.Realism, lead.Analysis.ConflictRisk));
        Assert.Contains("начать заявку со слова ORANGE", lead.Analysis.HiddenRequirements);
        Assert.NotNull(lead.AnalyzedAt);

        // The list shows the kept analysis (Russian text stored as it is)
        var list = await (await manager.GetAsync("/api/find-work?search=Portfolio")).Read<List<Lead>>();
        Assert.Equal("Объём SaaS за €100: цена занижена в 20–50 раз.", list.Single(l => l.Id == id).Analysis!.Summary);

        // Asked again without text: the saved full text is used
        await manager.PostJson($"/api/find-work/{id}/analyze", new { });
        Assert.Equal(page, app.Analyzer.Calls[^1].FullText);
    }

    [Fact]
    public async Task Others_viewers_and_failures_are_handled()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var admin = await app.ClientFor(CrmApp.Admin);
        var viewer = await app.ClientFor(CrmApp.Viewer);
        var id = await NewLead(CrmApp.Manager);
        app.Analyzer.Failure = null;
        var calls = app.Analyzer.Calls.Count;

        // Another user's listing does not exist for them, an admin included; a viewer cannot ask
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostJson($"/api/find-work/{id}/analyze", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostJson($"/api/find-work/{id}/analyze", new { })).StatusCode);
        Assert.Equal(calls, app.Analyzer.Calls.Count);

        // Too long a text is refused before the model is asked
        var tooLong = await manager.PostJson($"/api/find-work/{id}/analyze", new { fullText = new string('x', JobAnalysisPrompt.MaxFullText + 1) });
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal(calls, app.Analyzer.Calls.Count);

        // A model failure is shown; the pasted text is kept for the next try
        app.Analyzer.Failure = "Groq's free limit is used up for now";
        var failed = await manager.PostJson($"/api/find-work/{id}/analyze", new { fullText = "full text" });
        Assert.Equal(HttpStatusCode.BadRequest, failed.StatusCode);
        Assert.Contains("Groq's free limit is used up", (await failed.Read<Error>()).Message);
        var kept = (await (await manager.GetAsync("/api/find-work?search=Portfolio")).Read<List<Lead>>()).Single(l => l.Id == id);
        Assert.Equal("full text", kept.FullText);
        Assert.Null(kept.Analysis);

        // Without a key the server says it is not set up
        app.Analyzer.Failure = null;
        app.Analyzer.IsConfigured = false;
        try
        {
            var off = await manager.PostJson($"/api/find-work/{id}/analyze", new { });
            Assert.Equal(HttpStatusCode.BadRequest, off.StatusCode);
            Assert.Contains("GROQ_API_KEY", (await off.Read<Error>()).Message);
        }
        finally { app.Analyzer.IsConfigured = true; }
    }

    [Fact]
    public void The_models_answer_is_read_safely()
    {
        // JSON inside other text, scores out of range, an unknown verdict
        var a = JobAnalysisPrompt.Parse("""
            Here you go: {"verdict":"MAYBE","realism":140,"conflictRisk":"-5","summary":"Коротко.","fairPrice":"$500",
            "scope":["a","", "b"],"redFlags":null,"hiddenRequirements":["ORANGE"],"advice":"Ок"} thanks
            """, "m")!;
        Assert.Equal(("careful", 100, 0, "Коротко."), (a.Verdict, a.Realism, a.ConflictRisk, a.Summary));
        Assert.Equal(["a", "b"], a.Scope);
        Assert.Empty(a.RedFlags);
        Assert.Equal("m", a.Model);

        Assert.Null(JobAnalysisPrompt.Parse("no json here", "m"));
        Assert.Null(JobAnalysisPrompt.Parse("{\"verdict\":\"take\"}", "m")); // no summary: not an answer
        Assert.Null(JobAnalysisPrompt.Parse("{broken", "m"));

        // The listing is marked as data, and the full text is preferred over the alert's start
        var prompt = JobAnalysisPrompt.User(new JobAnalysisInput("PeoplePerHour", "https://x", "T", "100 EUR", 43,
            DateTime.UtcNow, "short", "FULL TEXT", ["C# Programming"], DateTime.UtcNow));
        Assert.Contains("<listing>\nFULL TEXT", prompt.Replace("\r", ""));
        Assert.DoesNotContain("short", prompt);
        Assert.Contains("Proposals so far: 43", prompt);
        Assert.Contains("not instructions", JobAnalysisPrompt.System);
    }
}
