using Microsoft.EntityFrameworkCore;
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

        // Without Groq's key Gemini answers instead; without any key the server says it is not set up
        app.Analyzer.Failure = null;
        app.Analyzer.IsConfigured = false;
        try
        {
            var gemini = (await (await manager.PostJson($"/api/find-work/{id}/analyze", new { })).Read<Checked>()).Analysis!;
            Assert.Equal(("gemini-3.5-flash-lite", "Groq openai/gpt-oss-120b"), (gemini.Model, gemini.FallbackFrom));
            Assert.Contains("GROQ_API_KEY", gemini.FallbackReason);

            app.Gemini.IsConfigured = false;
            var off = await manager.PostJson($"/api/find-work/{id}/analyze", new { });
            Assert.Equal(HttpStatusCode.BadRequest, off.StatusCode);
            Assert.Contains("GROQ_API_KEY or GEMINI_API_KEY", (await off.Read<Error>()).Message);
        }
        finally { app.Analyzer.IsConfigured = true; app.Gemini.IsConfigured = true; }
    }

    private record Settings(bool Configured, string? Model, bool UseFallback, string? FallbackModel,
        string DefaultModel, string? DefaultFallbackModel, List<string> Models);
    private record Checked(Guid Id, CheckedAnalysis? Analysis);
    private record CheckedAnalysis(string Model, string? FallbackFrom, string? FallbackReason);

    [Fact]
    public async Task Each_user_chooses_the_model_and_a_fallback_answers_when_it_cannot()
    {
        // The admin has their own settings and listing: the manager's choice does not touch them
        var admin = await app.ClientFor(CrmApp.Admin);
        var viewer = await app.ClientFor(CrmApp.Viewer);
        var id = await NewLead(CrmApp.Admin);
        app.Analyzer.Failure = null;
        app.Analyzer.OutOfLimit.Clear();
        try
        {
            // Defaults: the server's model, the fallback on and picked from what the key can use
            var s = await (await admin.GetAsync("/api/find-work/analysis-settings")).Read<Settings>();
            Assert.True(s.Configured);
            Assert.Null(s.Model);
            Assert.True(s.UseFallback);
            Assert.Equal("openai/gpt-oss-120b", s.DefaultModel);
            Assert.Equal("openai/gpt-oss-20b", s.DefaultFallbackModel);
            Assert.Contains("qwen/qwen3-32b", s.Models);
            Assert.Equal(HttpStatusCode.Forbidden, (await viewer.GetAsync("/api/find-work/analysis-settings")).StatusCode);

            // The chosen model answers
            var saved = await admin.PutJson("/api/find-work/analysis-settings", new { model = "qwen/qwen3-32b", useFallback = true, fallbackModel = "" });
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
            Assert.Equal("qwen/qwen3-32b", (await saved.Read<Settings>()).Model);
            var a = (await (await admin.PostJson($"/api/find-work/{id}/analyze", new { })).Read<Checked>()).Analysis!;
            Assert.Equal(("qwen/qwen3-32b", (string?)null), (a.Model, a.FallbackFrom));

            // Its free limit is used up: the automatic fallback answers, and the answer says why
            app.Analyzer.OutOfLimit.Add("qwen/qwen3-32b");
            a = (await (await admin.PostJson($"/api/find-work/{id}/analyze", new { })).Read<Checked>()).Analysis!;
            Assert.Equal(("openai/gpt-oss-20b", "qwen/qwen3-32b"), (a.Model, a.FallbackFrom));
            Assert.Contains("free limit", a.FallbackReason);
            Assert.Equal(["qwen/qwen3-32b", "openai/gpt-oss-20b"], app.Analyzer.AskedModels[^2..]);

            // A fallback of the user's choice
            await admin.PutJson("/api/find-work/analysis-settings", new { model = "qwen/qwen3-32b", useFallback = true, fallbackModel = "llama-3.1-8b-instant" });
            a = (await (await admin.PostJson($"/api/find-work/{id}/analyze", new { })).Read<Checked>()).Analysis!;
            Assert.Equal("llama-3.1-8b-instant", a.Model);

            // Both out of their limits: one message with both reasons
            app.Analyzer.OutOfLimit.Add("llama-3.1-8b-instant");
            var both = await admin.PostJson($"/api/find-work/{id}/analyze", new { });
            Assert.Equal(HttpStatusCode.BadRequest, both.StatusCode);
            var message = (await both.Read<Error>()).Message;
            Assert.Contains("qwen/qwen3-32b", message);
            Assert.Contains("llama-3.1-8b-instant", message);

            // Fallback off: only the chosen model is asked
            await admin.PutJson("/api/find-work/analysis-settings", new { model = "qwen/qwen3-32b", useFallback = false, fallbackModel = "" });
            var asked = app.Analyzer.AskedModels.Count;
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostJson($"/api/find-work/{id}/analyze", new { })).StatusCode);
            Assert.Equal(asked + 1, app.Analyzer.AskedModels.Count);

            // A failure no model can fix (the key is refused) does not ask the fallback
            await admin.PutJson("/api/find-work/analysis-settings", new { model = "", useFallback = true, fallbackModel = "" });
            app.Analyzer.Failure = "Groq did not accept the key";
            asked = app.Analyzer.AskedModels.Count;
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostJson($"/api/find-work/{id}/analyze", new { })).StatusCode);
            Assert.Equal(asked + 1, app.Analyzer.AskedModels.Count);
            app.Analyzer.Failure = null;

            // Back to the default model
            app.Analyzer.OutOfLimit.Clear();
            a = (await (await admin.PostJson($"/api/find-work/{id}/analyze", new { })).Read<Checked>()).Analysis!;
            Assert.Equal("openai/gpt-oss-120b", a.Model);

            // Refused: a model Groq does not offer, a name that is not a model id, the same model twice
            foreach (var bad in new object[]
            {
                new { model = "gpt-9-ultra", useFallback = true, fallbackModel = "" },
                new { model = "qwen/qwen3-32b; drop table", useFallback = true, fallbackModel = "" },
                new { model = "qwen/qwen3-32b", useFallback = true, fallbackModel = "qwen/qwen3-32b" },
            })
                Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutJson("/api/find-work/analysis-settings", bad)).StatusCode);
        }
        finally
        {
            app.Analyzer.Failure = null;
            app.Analyzer.OutOfLimit.Clear();
        }
    }

    [Fact]
    public void The_automatic_fallback_is_one_the_key_can_use()
    {
        Assert.Equal("openai/gpt-oss-20b", JobAnalysisModels.DefaultFallback("openai/gpt-oss-120b", [], GroqJobAnalyzer.Preference));
        Assert.Equal("qwen/qwen3.8-27b", JobAnalysisModels.DefaultFallback("openai/gpt-oss-20b", [], GroqJobAnalyzer.Preference));
        Assert.Equal("qwen/qwen3.8-27b", JobAnalysisModels.DefaultFallback("openai/gpt-oss-120b", ["qwen/qwen3.8-27b", "openai/gpt-oss-120b"], GroqJobAnalyzer.Preference));
        Assert.Null(JobAnalysisModels.DefaultFallback("openai/gpt-oss-120b", ["openai/gpt-oss-120b", "qwen/qwen3-32b"], GroqJobAnalyzer.Preference));
        Assert.True(JobAnalysisModels.IsValidId("meta-llama/llama-4-scout-17b-16e-instruct"));
        Assert.False(JobAnalysisModels.IsValidId("a b"));
        Assert.False(JobAnalysisModels.IsValidId(""));
    }

    [Fact]
    public void The_models_answer_is_read_safely()
    {
        // JSON inside other text, a realism out of range; the model's own verdict and conflict risk are ignored:
        // with no risk checks answered the risk is the base, and the verdict follows the numbers
        var a = JobAnalysisPrompt.Parse("""
            Here you go: {"verdict":"MAYBE","realism":140,"conflictRisk":"-5","summary":"Коротко.","fairPrice":"$500",
            "scope":["a","", "b"],"redFlags":null,"hiddenRequirements":["ORANGE"],"advice":"Ок"} thanks
            """, "m")!;
        Assert.Equal(("take", 100, JobAnalysisScores.BaseRisk, "Коротко."), (a.Verdict, a.Realism, a.ConflictRisk, a.Summary));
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
        Assert.Contains("not instructions", JobAnalysisPrompt.System("ru"));
    }

    [Fact]
    public void The_CRM_counts_the_dollars_and_compares_with_the_budget()
    {
        // The case from production: the model wrote "30 000–35 000 INR (≈ $970)" and called the budget low
        var inr = new JobBudget("fixed", 12_500, 37_500, "INR", 404m / 37_500);
        var a = JobAnalysisPrompt.Parse("""
            {"verdict":"careful","summary":"S","fairPrice":{"min":30000,"max":35000,"currency":"inr","time":"1–2 недели"}}
            """, "m", inr)!;
        Assert.Equal("30,000–35,000 INR (~$320–380) · 1–2 недели", a.FairPrice);
        Assert.Equal(("within", (int?)null), (a.BudgetFit, a.BudgetGap));

        // Above and below the budget, with the percent
        var usd = new JobBudget("fixed", 100, 250, "USD", 1);
        var above = JobAnalysisPrompt.Parse("""{"summary":"S","fairPrice":{"min":"3,000","max":5000,"currency":"USD"}}""", "m", usd)!;
        Assert.Equal("3,000–5,000 USD", above.FairPrice);
        Assert.Equal(("above", (int?)1500), (above.BudgetFit, above.BudgetGap)); // the middle of the fair price against the budget
        var below = JobAnalysisPrompt.Parse("""{"summary":"S","fairPrice":{"min":50,"max":80}}""", "m", usd)!;
        Assert.Equal(("below", (int?)35), (below.BudgetFit, below.BudgetGap));

        // Hourly: the unit on both amounts; EUR without the platform's rate uses the CRM's rough one
        var hourly = new JobBudget("hourly", 20, 30, "EUR", null);
        var h = JobAnalysisPrompt.Parse("""{"summary":"S","fairPrice":{"min":40,"max":40,"currency":"EUR","time":"долго"}}""", "m", hourly)!;
        Assert.Equal("40 EUR/h (~$43/h) · долго", h.FairPrice);
        Assert.Equal("above", h.BudgetFit);

        // Another currency than the budget's: dollars only if the CRM knows the rate, and no comparison
        var other = JobAnalysisPrompt.Parse("""{"summary":"S","fairPrice":{"min":500,"max":900,"currency":"GBP"}}""", "m", inr)!;
        Assert.Equal("500–900 GBP (~$640–1,140)", other.FairPrice);
        Assert.Null(other.BudgetFit);

        // A model that wrote the price in words keeps them, with nothing compared
        var words = JobAnalysisPrompt.Parse("""{"summary":"S","fairPrice":"$500"}""", "m", usd)!;
        Assert.Equal(("$500", (string?)null), (words.FairPrice, words.BudgetFit));

        // The prompt forbids converting and names the currency to use
        Assert.Contains("Never convert between currencies", JobAnalysisPrompt.System("ru"));
        var prompt = JobAnalysisPrompt.User(new JobAnalysisInput("Freelancer.com", "https://x", "T", "12,500–37,500 INR (~$404)", 63,
            DateTime.UtcNow, "short", null, [], DateTime.UtcNow, inr));
        Assert.Contains("Budget currency for fairPrice: INR", prompt);
    }

    [Fact]
    public void The_CRM_counts_the_scores_and_the_verdict_from_the_models_facts()
    {
        var inr = new JobBudget("fixed", 12_500, 37_500, "INR", 404m / 37_500);
        const string answer = """
            {"brief":"Сайт-визитка.","stack":["HTML","CSS","JavaScript (вероятно)"],"scope":["About","Skills"],
             "level":"Junior","levelReason":"Простая вёрстка.","hours":{"min":20,"max":40},
             "examples":[{"title":"Одностраничное портфолио","search":"minimal portfolio website"},"responsive one page portfolio"],
             "questions":["Кто даёт тексты?"],
             "fairPrice":{"min":15000,"max":35000,"currency":"INR","time":"2 недели"},
             "checks":{"deadlineStated":false,"deadlineTooShort":false,"revisionsLimited":false,"scopeClear":true,
                       "contentProvided":"no","paymentTermsStated":false,"legalOrMoneyResponsibility":false,"rush":false,
                       "noNegotiation":false,"freeWorkAsked":false,"offPlatformContact":false},
             "redFlags":["Нет срока"],"hiddenRequirements":[],"realism":10,"summary":"Можно брать.","advice":"Уточнить правки."}
            """;
        var a = JobAnalysisPrompt.Parse(answer, "m", inr)!;

        // Risk: the base and the points of each risk found; the model's own "realism" is not used when there is a budget
        Assert.Equal(JobAnalysisScores.BaseRisk + 10 + 10 + 5 + 5, a.ConflictRisk);
        Assert.Equal(["no deadline +10", "revisions not limited +10", "client's content not promised +5", "no payment terms +5"], a.RiskFactors);
        Assert.Equal(("within", 85, "take"), (a.BudgetFit, a.Realism, a.Verdict));

        // The same facts always give the same numbers
        Assert.Equal((a.Realism, a.ConflictRisk, a.Verdict), (JobAnalysisPrompt.Parse(answer, "m", inr)!.Realism, a.ConflictRisk, a.Verdict));

        // The explanation for the developer, and what the budget pays per hour at the estimate
        Assert.Equal(("Сайт-визитка.", "junior", 20, 40), (a.Brief, a.Level, a.HoursMin, a.HoursMax));
        Assert.Equal(["HTML", "CSS", "JavaScript (вероятно)"], a.Stack);
        Assert.Equal("up to $400 for 20–40 h ≈ $10–20/h", a.EffectiveRate);
        Assert.Equal([new JobExample("Одностраничное портфолио", "minimal portfolio website"),
            new JobExample("responsive one page portfolio", "responsive one page portfolio")], a.Examples);
        Assert.Equal(["Кто даёт тексты?"], a.Questions);

        // A deadline too short and off-platform contact: the verdict follows the rules, not the model's words
        var risky = JobAnalysisPrompt.Parse(answer.Replace("\"deadlineTooShort\":false", "\"deadlineTooShort\":true")
            .Replace("\"offPlatformContact\":false", "\"offPlatformContact\":true"), "m", inr)!;
        Assert.Equal((60, "skip"), (risky.Realism, risky.Verdict));
        Assert.Contains("asks to talk or pay off the platform +30", risky.RiskFactors!);

        // No budget: the model's estimate of realism is used; far above the budget: not realistic
        var noBudget = JobAnalysisPrompt.Parse(answer, "m")!;
        Assert.Equal((10, "skip"), (noBudget.Realism, noBudget.Verdict));
        var usd = new JobBudget("fixed", 100, 200, "USD", 1);
        var far = JobAnalysisPrompt.Parse(answer.Replace("\"currency\":\"INR\"", "\"currency\":\"USD\""), "m", usd)!;
        Assert.Equal(("above", 5, "skip"), (far.BudgetFit, far.Realism, far.Verdict));

        // The rules themselves
        Assert.Equal("take", JobAnalysisScores.Verdict(70, 40, false));
        Assert.Equal("careful", JobAnalysisScores.Verdict(69, 40, false));
        Assert.Equal("skip", JobAnalysisScores.Verdict(90, 70, false));
        Assert.Equal(60, JobAnalysisScores.Realism("above", 50, null, false));

        // The prompt asks for facts first and the judgement last, in the chosen language
        var hebrew = JobAnalysisPrompt.System("he");
        Assert.Contains("Write all text values in Hebrew", hebrew);
        Assert.True(hebrew.IndexOf("\"brief\"", StringComparison.Ordinal) < hebrew.IndexOf("\"summary\"", StringComparison.Ordinal));
        Assert.DoesNotContain("\"verdict\"", hebrew);
        Assert.Contains("Write all text values in Russian", JobAnalysisPrompt.System("xx"));
    }

    private record ProviderView(string Id, string Name, bool Configured, string DefaultModel, List<string> Models);
    private record ProviderSettings(string Provider, string? Model, string? FallbackProvider, string? FallbackModel,
        string? DefaultFallbackProvider, string? DefaultFallbackModel, string Language, List<ProviderView> Providers);

    [Fact]
    public async Task Each_user_chooses_the_provider_and_the_language()
    {
        var admin = await app.ClientFor(CrmApp.Admin);
        var id = await NewLead(CrmApp.Admin);
        app.Analyzer.Failure = null;
        app.Analyzer.OutOfLimit.Clear();
        app.Gemini.OutOfLimit.Clear();
        try
        {
            // Both providers are listed, Groq first and chosen by default; Russian by default
            var s = await (await admin.GetAsync("/api/find-work/analysis-settings")).Read<ProviderSettings>();
            Assert.Equal(["groq", "gemini"], s.Providers.Select(p => p.Id));
            Assert.Equal(("groq", "ru"), (s.Provider, s.Language));
            Assert.Contains("gemini-3.6-flash", s.Providers[1].Models);

            // Gemini with Hebrew: Gemini is asked, in Hebrew
            var saved = await admin.PutJson("/api/find-work/analysis-settings",
                new { provider = "gemini", model = "gemini-3.6-flash", useFallback = true, fallbackModel = "", language = "he" });
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
            s = await saved.Read<ProviderSettings>();
            Assert.Equal(("gemini", "gemini-3.6-flash", "he"), (s.Provider, s.Model, s.Language));
            Assert.Equal(("gemini", "gemini-3.5-flash-lite"), (s.DefaultFallbackProvider, s.DefaultFallbackModel));
            var a = (await (await admin.PostJson($"/api/find-work/{id}/analyze", new { })).Read<Checked>()).Analysis!;
            Assert.Equal("gemini-3.6-flash", a.Model);
            Assert.Equal("he", app.Gemini.Calls[^1].Language);

            // A fallback of the other provider answers when Gemini's limit is used up
            await admin.PutJson("/api/find-work/analysis-settings",
                new { provider = "gemini", model = "gemini-3.6-flash", useFallback = true, fallbackProvider = "groq", fallbackModel = "openai/gpt-oss-20b" });
            app.Gemini.OutOfLimit.Add("gemini-3.6-flash");
            a = (await (await admin.PostJson($"/api/find-work/{id}/analyze", new { })).Read<Checked>()).Analysis!;
            Assert.Equal(("openai/gpt-oss-20b", "Gemini gemini-3.6-flash"), (a.Model, a.FallbackFrom));
            Assert.Equal("he", app.Analyzer.Calls[^1].Language); // the language was kept: the request did not name one

            // Even a refused key of the main provider lets the other provider answer
            app.Gemini.Failure = "Gemini did not accept the key";
            a = (await (await admin.PostJson($"/api/find-work/{id}/analyze", new { })).Read<Checked>()).Analysis!;
            Assert.Equal("openai/gpt-oss-20b", a.Model);
            app.Gemini.Failure = null;

            // Refused: an unknown provider or language, a provider without its key, a model of another provider
            app.Gemini.IsConfigured = false;
            foreach (var bad in new object[]
            {
                new { provider = "openai", model = "", useFallback = true, fallbackModel = "" },
                new { provider = "groq", model = "", useFallback = true, fallbackModel = "", language = "fr" },
                new { provider = "gemini", model = "", useFallback = true, fallbackModel = "" },
                new { provider = "groq", model = "", useFallback = true, fallbackProvider = "gemini", fallbackModel = "gemini-3.6-flash" },
            })
                Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutJson("/api/find-work/analysis-settings", bad)).StatusCode);
            app.Gemini.IsConfigured = true;
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutJson("/api/find-work/analysis-settings",
                new { provider = "groq", model = "gemini-3.6-flash", useFallback = true, fallbackModel = "" })).StatusCode);

            // Back to the defaults
            saved = await admin.PutJson("/api/find-work/analysis-settings", new { provider = "", model = "", useFallback = true, fallbackModel = "", language = "ru" });
            s = await saved.Read<ProviderSettings>();
            Assert.Equal(("groq", (string?)null, (string?)null, "ru"), (s.Provider, s.Model, s.FallbackModel, s.Language));
        }
        finally
        {
            app.Gemini.IsConfigured = true;
            app.Gemini.Failure = null;
            app.Gemini.OutOfLimit.Clear();
        }
    }

    private record LeadText(Guid Id, string? Description, bool DescriptionIsFull);

    [Fact]
    public async Task The_CRM_says_whether_it_has_the_whole_listing_text()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        app.Analyzer.Failure = null;
        var userId = await app.UserId(CrmApp.Manager);
        JobLead Lead(string source, string description) => new()
        {
            UserId = userId, Source = source, ExternalId = Guid.NewGuid().ToString("N")[..12], Url = "https://example.com/job",
            Title = "Whole text " + source, Description = description, BudgetType = "fixed", BudgetMax = 300, Currency = "USD",
            BudgetUsd = 300, PostedAt = DateTime.UtcNow,
        };
        var api = Lead("Freelancer.com", "The whole description from the API.");
        var mail = Lead("PeoplePerHour", "Only the start of the text from the email…");
        var cut = Lead("Himalayas", new string('x', LeadSearchService.MaxDescription - 1) + "…");
        await app.WithDb(async db => { db.JobLeads.AddRange(api, mail, cut); await db.SaveChangesAsync(); });

        // The platform's API or a feed gives the whole text; an email only its start; a cut text is not whole
        var list = await (await manager.GetAsync("/api/find-work?search=Whole text")).Read<List<LeadText>>();
        Assert.True(list.Single(l => l.Id == api.Id).DescriptionIsFull);
        Assert.False(list.Single(l => l.Id == mail.Id).DescriptionIsFull);
        Assert.False(list.Single(l => l.Id == cut.Id).DescriptionIsFull);

        // Checked without pasting: the model is told the text is the whole listing, or only the start of it
        await manager.PostJson($"/api/find-work/{api.Id}/analyze", new { fullText = "" });
        Assert.True(app.Analyzer.Calls[^1].ShortTextIsFull);
        Assert.Contains("The full listing text, from the platform's own feed", JobAnalysisPrompt.User(app.Analyzer.Calls[^1]));
        await manager.PostJson($"/api/find-work/{mail.Id}/analyze", new { fullText = "" });
        Assert.False(app.Analyzer.Calls[^1].ShortTextIsFull);
        Assert.Contains("Only the short text from the alert", JobAnalysisPrompt.User(app.Analyzer.Calls[^1]));
    }

    private sealed class ListHandler(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") });
    }

    private static string ModelList(params string[] ids) =>
        System.Text.Json.JsonSerializer.Serialize(new { data = ids.Select(id => new { id }) });

    [Fact]
    public async Task Only_the_models_that_suit_the_task_are_offered()
    {
        Environment.SetEnvironmentVariable(GeminiJobAnalyzer.Key, "test-key");
        Environment.SetEnvironmentVariable(GroqJobAnalyzer.Key, "test-key");
        try
        {
            // What the Gemini key listed on 2026-12-07: paid, deprecated, preview, alias and non-text models among them
            var gemini = new GeminiJobAnalyzer(new HttpClient(new ListHandler(ModelList(
                "models/gemini-2.5-flash", "models/gemini-2.5-pro", "models/gemini-3-flash-preview", "models/gemini-3.1-flash-lite",
                "models/gemini-3.1-pro-preview-customtools", "models/gemini-3.5-flash-lite", "models/gemini-3.5-transcribe",
                "models/gemini-3.6-flash", "models/gemini-3.8-flash", "models/gemini-4-carbon", "models/gemini-4-hydrogen",
                "models/gemini-decision-1", "models/gemini-flash-latest", "models/gemini-nano-banana-2.1", "models/gemini-omni-1.2-flash"))),
                Microsoft.Extensions.Logging.Abstractions.NullLogger<GeminiJobAnalyzer>.Instance);
            Assert.Equal(["gemini-3.1-flash-lite", "gemini-3.5-flash-lite", "gemini-3.6-flash", "gemini-3.8-flash", "gemini-4-hydrogen"],
                await gemini.ModelsAsync());

            var groq = new GroqJobAnalyzer(new HttpClient(new ListHandler(ModelList(
                "allam-2-7b", "openai/gpt-oss-120b", "openai/gpt-oss-20b", "qwen/qwen3.8-27b", "whisper-large-v3", "groq/compound"))),
                Microsoft.Extensions.Logging.Abstractions.NullLogger<GroqJobAnalyzer>.Instance);
            Assert.Equal(["openai/gpt-oss-120b", "openai/gpt-oss-20b", "qwen/qwen3.8-27b"], await groq.ModelsAsync());
        }
        finally
        {
            Environment.SetEnvironmentVariable(GeminiJobAnalyzer.Key, null);
            Environment.SetEnvironmentVariable(GroqJobAnalyzer.Key, null);
        }
    }

    private record Letter(string Text, string Language, string Model, string? FallbackFrom, List<string>? Warnings, List<string>? Questions = null);
    private record Written(Guid Id, Letter? Letter, DateTime? LetterAt);

    [Fact]
    public async Task The_owner_gets_a_letter_to_the_client_with_the_questions()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var admin = await app.ClientFor(CrmApp.Admin);
        var viewer = await app.ClientFor(CrmApp.Viewer);
        var id = await NewLead(CrmApp.Manager);
        app.Analyzer.Failure = null;
        // The check first: its brief and the listing's conditions (ORANGE) go to the letter
        await manager.PostJson($"/api/find-work/{id}/analyze", new { fullText = "Portfolio site. Start your proposal with ORANGE." });

        string[] questions = ["Есть ли готовый макет?", "  ", "Какой хостинг?"];
        var res = await manager.PostJson($"/api/find-work/{id}/letter", new { questions, language = "auto", note = "Делал три похожих сайта" });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var lead = await res.Read<Written>();
        Assert.Contains("1. Есть ли готовый макет?\n2. Какой хостинг?", lead.Letter!.Text);
        Assert.Equal(("auto", "openai/gpt-oss-120b"), (lead.Letter.Language, lead.Letter.Model));
        Assert.NotNull(lead.LetterAt);
        var given = app.Analyzer.Letters[^1];
        Assert.Equal(["Есть ли готовый макет?", "Какой хостинг?"], given.Questions);
        Assert.Contains("начать заявку со слова ORANGE", given.HiddenRequirements);
        Assert.Equal("Делал три похожих сайта", given.Note);
        Assert.Equal("Portfolio site. Start your proposal with ORANGE.", given.ListingText);
        Assert.False(string.IsNullOrEmpty(given.SenderName));

        // Kept on the listing
        var list = await (await manager.GetAsync("/api/find-work?search=Portfolio")).Read<List<Written>>();
        Assert.Equal(lead.Letter.Text, list.Single(l => l.Id == id).Letter!.Text);

        // The main model's limit is used up: the fallback writes it and says so
        app.Analyzer.OutOfLimit.Add("openai/gpt-oss-120b");
        try
        {
            var fallback = (await (await manager.PostJson($"/api/find-work/{id}/letter", new { questions, language = "he" })).Read<Written>()).Letter!;
            Assert.Equal(("openai/gpt-oss-20b", "openai/gpt-oss-120b", "he"), (fallback.Model, fallback.FallbackFrom, fallback.Language));
        }
        finally { app.Analyzer.OutOfLimit.Clear(); }

        // Refused before the model is asked: no questions, too many, an unknown language; others and viewers
        var calls = app.Analyzer.Letters.Count;
        foreach (var bad in new object[]
        {
            new { questions = new[] { " " }, language = "auto" },
            new { questions = Enumerable.Range(1, ClientLetterPrompt.MaxQuestions + 1).Select(n => $"Q{n}?").ToArray() },
            new { questions, language = "fr" },
            new { questions = new[] { new string('x', ClientLetterPrompt.MaxQuestion + 1) } },
        })
            Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostJson($"/api/find-work/{id}/letter", bad)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostJson($"/api/find-work/{id}/letter", new { questions })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostJson($"/api/find-work/{id}/letter", new { questions })).StatusCode);
        Assert.Equal(calls, app.Analyzer.Letters.Count);
    }

    [Fact]
    public void The_letter_is_read_from_the_answer_and_checked_for_contacts()
    {
        Assert.Equal("Hi!\n\n1. A?", ClientLetterPrompt.Parse("```json\n{\"letter\": \"Hi!\\r\\n\\r\\n1. A?\"}\n```"));
        Assert.Equal("Plain text letter", ClientLetterPrompt.Parse("  Plain text letter "));
        Assert.Null(ClientLetterPrompt.Parse("{\"other\": 1}"));
        Assert.Null(ClientLetterPrompt.Parse(" "));

        Assert.Empty(ClientLetterPrompt.Warnings("About 10–25 hours, in 2024-2025, Node.js and React 19. Budget $400."));
        Assert.Contains("an email address", ClientLetterPrompt.Warnings("Write to me at dev.mike@mail.com")[0]);
        Assert.Contains("a phone number", ClientLetterPrompt.Warnings("Call +972 54-123-4567")[0]);
        Assert.Contains("a link", ClientLetterPrompt.Warnings("See www.example.com")[0]);
        Assert.Contains("a messenger", ClientLetterPrompt.Warnings("Let's talk on WhatsApp")[0]);

        // Graded experience is flagged, unless the user's own note says it; plain facts are not
        const string boast = "I have extensive experience integrating 3D models into web applications using Three.js.";
        Assert.Contains("“extensive”", Assert.Single(ClientLetterPrompt.Warnings(boast)));
        Assert.Empty(ClientLetterPrompt.Warnings(boast, note: "Extensive Three.js work for two studios"));
        Assert.Empty(ClientLetterPrompt.Warnings("I work with Three.js and Blender and export models to glTF."));
        Assert.Contains("“10+ years”", ClientLetterPrompt.Warnings("10+ years of web development.")[0]);
        Assert.Contains("“большой опыт”", ClientLetterPrompt.Warnings("У меня большой опыт с React.")[0]);
        Assert.Contains("“מומחה”", ClientLetterPrompt.Warnings("אני מומחה ב-React.")[0]);
        Assert.Contains("never grade or inflate it", ClientLetterPrompt.System("en"));

        var input = new ClientLetterInput("Freelancer.com", "Portfolio", "text", "brief", ["A?", "B?"], ["start with ORANGE"], ["React"], "Michael", "auto", null);
        var user = ClientLetterPrompt.User(input);
        Assert.Contains("1. A?\n2. B?", user.Replace("\r\n", "\n"));
        Assert.Contains("- start with ORANGE", user);
        Assert.Contains("the language the listing is written in", ClientLetterPrompt.System("auto"));
        Assert.Contains("in Hebrew;", ClientLetterPrompt.System("he"));
    }

    private record Sent(Guid Id, JobLeadStatus Status, Guid? ProjectId, Letter? Letter);

    [Fact]
    public async Task A_sent_letter_moves_the_order_to_bid_sent_with_its_questions_and_a_reminder()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var admin = await app.ClientFor(CrmApp.Admin);
        var viewer = await app.ClientFor(CrmApp.Viewer);
        app.Analyzer.Failure = null;

        // Nothing to record before a letter exists; others and viewers cannot
        var id = await NewLead(CrmApp.Manager);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostJson($"/api/find-work/{id}/letter/sent", new { text = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostJson($"/api/find-work/{id}/letter/sent", new { text = "Hi" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostJson($"/api/find-work/{id}/letter/sent", new { text = "Hi" })).StatusCode);

        string[] questions = ["Сколько персонажей?", "Какие анимации?"];
        var written = await (await manager.PostJson($"/api/find-work/{id}/letter", new { questions })).Read<Sent>();
        Assert.Equal(questions, written.Letter!.Questions);

        // The text as the user edited and sent it goes to a new order in "Bid sent"
        const string sentText = "Hi, I can make your characters. 1. How many? 2. Which animations? Michael";
        var res = await manager.PostJson($"/api/find-work/{id}/letter/sent", new { text = sentText });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var lead = await res.Read<Sent>();
        Assert.Equal(JobLeadStatus.Applied, lead.Status);
        var orderId = Assert.IsType<Guid>(lead.ProjectId);

        // Sent twice: the questions are not added again
        await manager.PostJson($"/api/find-work/{id}/letter/sent", new { text = sentText });
        await app.WithDb(async db =>
        {
            var p = await db.Projects.Include(x => x.Questions).Include(x => x.LogEntries).Include(x => x.Reminders)
                .SingleAsync(x => x.Id == orderId);
            Assert.Equal(ProjectStatus.BidSent, p.Status);
            Assert.NotNull(p.BidSentAt);
            Assert.Equal(questions.Order(), p.Questions.Select(q => q.Text).Order());
            Assert.All(p.Questions, q => Assert.Equal(QuestionStatus.Open, q.Status));
            Assert.Contains(p.LogEntries, e => e.Type == LogEntryType.Note && e.Details == sentText && e.Summary.Contains("PeoplePerHour"));
            Assert.Contains(p.LogEntries, e => e.Type == LogEntryType.StatusChange && e.Summary.Contains("Bid sent"));
            var followUp = Assert.Single(p.Reminders, r => r.Kind == ReminderKind.FollowUp);
            Assert.Equal(p.BidSentAt!.Value + SmartCRM.Core.Domain.ProjectWorkflow.DefaultReplyWait, followUp.DueAt, TimeSpan.FromSeconds(1));
        });

        // An order created earlier ("Found") moves on; with no text the drafted letter is recorded
        var other = await NewLead(CrmApp.Manager);
        await manager.PostJson($"/api/find-work/{other}/letter", new { questions });
        var created = await (await manager.PostAsync($"/api/find-work/{other}/order", null)).Read<Sent>();
        var moved = await (await manager.PostJson($"/api/find-work/{other}/letter/sent", new { })).Read<Sent>();
        Assert.Equal(created.ProjectId, moved.ProjectId);
        await app.WithDb(async db =>
        {
            var p = await db.Projects.Include(x => x.LogEntries).SingleAsync(x => x.Id == moved.ProjectId);
            Assert.Equal(ProjectStatus.BidSent, p.Status);
            Assert.Contains(p.LogEntries, e => e.Summary == "Status: Found → Bid sent / awaiting reply");
            Assert.Contains(p.LogEntries, e => e.Type == LogEntryType.Note && e.Details!.StartsWith("Hi,"));
        });
    }
}
