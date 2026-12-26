using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartCRM.API.Controllers;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.Tests;

/// <summary>What is believed of a language model's answer about a vacancy.</summary>
public class VacancyReadingPromptTests
{
    private static readonly VacancyFacts Known = new()
    {
        Title = "Support Agent", City = "Haifa",
        Description = "We are hiring!  Work from home, Sunday–Thursday 17:00-01:00 Israel time. Pay: 9,500 - 11K ILS a month. You need “fluent” English and Zendesk. 2 years of experience.",
    };

    private static (VacancyFacts Facts, Dictionary<string, string> Quotes, List<string> LeftOut) Read(object facts, VacancyFacts? known = null, string? translation = null) =>
        VacancyReadingPrompt.Merge("```json\n" + JsonSerializer.Serialize(new { translation, facts }) + "\n```", known ?? Known)!.Value;

    private static object F(object value, object quote) => new { value, quote };

    [Fact]
    public void Facts_with_their_words_in_the_text_fill_only_blanks()
    {
        var (f, quotes, unproved) = Read(new
        {
            format = F("Remote", "work from home"), workDays = F(new[] { "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday" }, "Sunday-Thursday"),
            workFrom = F("17:00", "17:00-01:00"), workTo = F("01:00", "17:00-01:00"), workTimeZone = F("Asia/Jerusalem", "Israel time"),
            salaryFrom = F(9500, "9,500 - 11K ILS"), salaryTo = F(11000, "9,500 - 11K ILS"), currency = F("ILS", "ILS"), salaryPer = F("Month", "a month"),
            languages = F(new[] { new { language = "English", written = "Fluent" } }, "\"fluent\" English"), skills = F(new[] { "Zendesk", "Jira" }, "not these words"),
            experienceYears = F(2, new[] { "2 years", "experience" }), city = F("Tel Aviv", "Work from home"),
        }, translation: "Поддержка из дома");
        Assert.Equal((WorkFormat.Remote, "17:00", "01:00", "Asia/Jerusalem", 5), (f.Format, f.WorkFrom, f.WorkTo, f.WorkTimeZone, f.WorkDays!.Count));
        Assert.Equal((9500m, 11000m, "ILS", PayPeriod.Month), (f.SalaryFrom, f.SalaryTo, f.Currency, f.SalaryPer));
        Assert.Equal(("Поддержка из дома", "Haifa"), (f.Translation, f.City));
        Assert.Equal(["Zendesk"], f.Skills);
        Assert.Equal("English", Assert.Single(f.Languages!).Language);
        Assert.Empty(unproved);
        Assert.Equal("work from home", quotes["format"]);
        Assert.False(quotes.ContainsKey("city"));
    }

    [Fact]
    public void Invented_facts_are_thrown_away()
    {
        var (f, quotes, unproved) = Read(new
        {
            format = F("Remote", "fully remote"), salaryFrom = F(12000, "9,500 - 11K ILS"), workFrom = F("09:00", "17:00-01:00"), paidAccess = F(false, ""),
            employment = F("Sometimes", "We are hiring"), deadline = F("soon", "We are hiring"), degreeRequired = new { value = true }, officeTraining = new { value = false }, experienceYears = F(0, "We are hiring"),
        });
        Assert.Equal((null, null, null, null, null), (f.Format, f.SalaryFrom, f.WorkFrom, f.PaidAccess, f.Employment));
        Assert.Empty(quotes);
        Assert.Equal(7, unproved.Count);
        Assert.Null(VacancyReadingPrompt.Merge("Sorry, I cannot", Known));
        Assert.Null(VacancyReadingPrompt.Merge("{broken}", Known));
    }

    [Fact]
    public void Levels_are_read_as_vacancies_call_them_and_blanks_are_blanks()
    {
        var known = new VacancyFacts { Title = "Agent", Description = "Excellent spoken and written English, careful discovery. German. 5+ years in sales. Customer-call windows in Eastern time." };
        var (f, quotes, leftOut) = Read(new
        {
            company = null as object, salaryFrom = new { value = null as object, quote = null as object }, flexibleHours = F(false, "Customer-call windows in Eastern time"),
            languages = F(new object[] { new { language = "English", written = "Excellent", spoken = "C1" }, new { language = "German", written = "some" } }, "Excellent spoken ... English"),
            experienceYears = F(5, "5+ years"),
        }, known);
        Assert.Equal([new LanguageSkill { Language = "English", Written = LanguageLevel.Fluent, Spoken = LanguageLevel.Fluent }, new LanguageSkill { Language = "German" }], f.Languages);
        Assert.Equal((5m, false, null, null), ((decimal?)f.ExperienceYears, f.FlexibleHours, f.Company, f.SalaryFrom));
        Assert.Empty(leftOut);
        Assert.Equal("Excellent spoken … English", quotes["languages"]);
    }

    [Fact]
    public void Hours_in_a_Hebrew_vacancy_are_in_Israel()
    {
        var known = new VacancyFacts { Title = "נציג תמיכה", Description = "משרה מהבית, ימים א׳-ה׳ בשעות 17:00–23:00, שכר 45 ₪ לשעה" };
        var (f, quotes, _) = Read(new { workFrom = F("17:00", "17:00-23:00"), workTo = F("23:00", "17:00-23:00"), salaryFrom = F(45, "45 ₪"), currency = F("ILS", "₪ לשעה") }, known);
        Assert.Equal(("Asia/Jerusalem", 45m, "ILS"), (f.WorkTimeZone, f.SalaryFrom, f.Currency));
        Assert.Equal("", quotes["workTimeZone"]);
        Assert.True(f.FromMyCountry);
        Assert.False(VacancyReadingPrompt.Merge("{}", known with { FromMyCountry = false })!.Value.Facts.FromMyCountry);
        Assert.Null(VacancyReadingPrompt.Merge("{}", known, "Georgia")!.Value.Facts.FromMyCountry);
    }
}

/// <summary>The strong and weak sides of a vacancy.</summary>
public class VacancyAnalysisTests(CrmApp app) : IClassFixture<CrmApp>
{
    private static async Task<T> Read<T>(HttpResponseMessage res)
    {
        var text = await res.Content.ReadAsStringAsync();
        Assert.True(res.IsSuccessStatusCode, text);
        return JsonSerializer.Deserialize<T>(text, FactsJson.Options)!;
    }

    [Fact]
    public async Task The_analysis_keeps_points_with_the_vacancys_words_and_the_verdict_follows_the_profile()
    {
        var client = await app.ClientFor(CrmApp.Admin);
        var other = await app.ClientFor(CrmApp.Manager);
        var risks = new Dictionary<string, object>();
        app.Analyzer.Json = _ => JsonSerializer.Serialize(new
        {
            strengths = new[] { new { text = "Из дома", quote = "from home" }, new { text = "Большая премия", quote = "huge bonus" } }, weaknesses = new[] { new { text = "Вечер занят", quote = "18:00 ... 22:00" } },
            missing = new[] { "оплата" }, myStrengths = new[] { new { text = "Удалённо", from = "formats" }, new { text = "Свободен вечером", from = "freeTime" }, new { text = "Знает иврит", from = "languages" }, new { text = "Любит ездить", from = "mood" } },
            myGaps = new[] { new { text = "Нужен опыт", from = "experienceYears" }, new { text = "Не удалённо", from = "formats" }, new { text = "Нужен Zendesk", from = "skills" } }, risks, summary = "Стоит откликнуться", advice = "Спросить об оплате",
        });
        object Facts(string format) => new { title = "Chat agent", url = "https://b.test/1", format, description = "Answer customers in chat from home, Monday to Friday, 18:00-22:00. Pay the starter kit first." };
        var id = (await Read<VacancyDetailsDto>(await client.PostJson("/api/vacancies", Facts("Remote")))).Vacancy.Id;
        await Read<JobProfileDto>(await client.PostJson("/api/vacancies/profiles", new { name = "Home", criteria = new { formats = new[] { "Remote" }, skills = new[] { "chat" }, notes = "private words", rules = new { Format = new { level = "Required" } } } }));
        Assert.Null((await Read<VacancyDetailsDto>(await client.GetAsync($"/api/vacancies/{id}"))).Vacancy.Verdict);

        var v = (await Read<VacancyDetailsDto>(await client.PostJson($"/api/vacancies/{id}/analyze", new { }))).Vacancy;
        Assert.Equal(("Из дома", 5, "apply", "Home"), (Assert.Single(v.Analysis.Strengths).Text, v.Analysis.LeftOut, v.Verdict, v.Analysis.Profile));
        Assert.Single(v.Analysis.Weaknesses);
        // Hours are not in the profile, languages neither; the experience is asked, but he may have it
        Assert.Equal(["Удалённо"], v.Analysis.MyStrengths);
        Assert.Equal(["Нужен Zendesk"], v.Analysis.MyGaps);
        Assert.Equal(["Нужен опыт"], v.Analysis.NotInProfile);
        var asked = app.Analyzer.JsonAsked[^1].User;
        Assert.Contains("chat", asked);
        Assert.DoesNotContain("private words", asked);

        // A risk needs its words as well; asked to pay, it is better to skip
        risks["paymentAsked"] = new { quote = "send money" };
        Assert.Equal("apply", (await Read<VacancyDetailsDto>(await client.PostJson($"/api/vacancies/{id}/analyze", new { }))).Vacancy.Verdict);
        risks["paymentAsked"] = new { quote = "Pay the starter kit first" };
        Assert.Equal("skip", (await Read<VacancyDetailsDto>(await client.PostJson($"/api/vacancies/{id}/analyze", new { }))).Vacancy.Verdict);
        risks.Clear();
        risks["rush"] = new { quote = "first" };
        Assert.Equal("careful", (await Read<VacancyDetailsDto>(await client.PostJson($"/api/vacancies/{id}/analyze", new { }))).Vacancy.Verdict);
        // The facts changed: the verdict follows without asking again
        Assert.Equal("skip", (await Read<VacancyDetailsDto>(await client.PutJson($"/api/vacancies/{id}", Facts("Office")))).Vacancy.Verdict);

        Assert.Equal(HttpStatusCode.NotFound, (await other.PostJson($"/api/vacancies/{id}/analyze", new { })).StatusCode);
        app.Analyzer.Json = _ => "no";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostJson($"/api/vacancies/{id}/analyze", new { })).StatusCode);
    }
}

/// <summary>Reading by the button, by the queue and after the scheduled search.</summary>
public class VacancyReaderTests(CrmApp app) : IClassFixture<CrmApp>
{
    private const string Long = "Answer customers in chat from home, Monday to Friday, 18:00-22:00 Israel time. Written English is needed.";

    private static async Task<T> Read<T>(HttpResponseMessage res)
    {
        var text = await res.Content.ReadAsStringAsync();
        Assert.True(res.IsSuccessStatusCode, text);
        return JsonSerializer.Deserialize<T>(text, FactsJson.Options)!;
    }

    private static string Answer(string from = "18:00") => JsonSerializer.Serialize(new
    {
        translation = "Отвечать клиентам в чате",
        facts = new
        {
            format = new { value = "Remote", quote = "from home" }, workDays = new { value = new[] { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday" }, quote = "Monday to Friday" },
            workFrom = new { value = from, quote = "18:00-22:00" }, workTo = new { value = "22:00", quote = "18:00-22:00" }, workTimeZone = new { value = "Asia/Jerusalem", quote = "Israel time" },
        },
    });

    private async Task<T> With<T>(Func<IServiceProvider, Task<T>> action)
    {
        using var scope = app.Services.CreateScope();
        return await action(scope.ServiceProvider);
    }

    [Fact]
    public async Task The_button_reads_marks_and_keeps_what_the_user_wrote()
    {
        var client = await app.ClientFor(CrmApp.Admin);
        var other = await app.ClientFor(CrmApp.Manager);
        app.Analyzer.Json = _ => Answer();
        var id = (await Read<VacancyDetailsDto>(await client.PostJson("/api/vacancies", new { title = "Chat agent", url = "https://a.test/1", description = Long, workTo = "21:00" }))).Vacancy.Id;
        var v = (await Read<VacancyDetailsDto>(await client.PostJson($"/api/vacancies/{id}/read", new { }))).Vacancy;
        Assert.Equal((WorkFormat.Remote, "18:00", "21:00", "Отвечать клиентам в чате"), (v.Facts.Format, v.Facts.WorkFrom, v.Facts.WorkTo, v.Facts.Translation));
        Assert.Equal("from home", v.Reading.Quotes["format"]);
        Assert.False(v.Reading.Quotes.ContainsKey("workTo"));
        Assert.DoesNotContain(CrmApp.Admin, app.Analyzer.JsonAsked[^1].User);

        // A value changed by the user is his: it loses the mark and the next reading leaves it
        await Read<VacancyDetailsDto>(await client.PutJson($"/api/vacancies/{id}", new { title = "Chat agent", url = "https://a.test/1", description = Long, workTo = "21:00", format = "Hybrid", workFrom = "18:00" }));
        v = (await Read<VacancyDetailsDto>(await client.PostJson($"/api/vacancies/{id}/read", new { }))).Vacancy;
        Assert.Equal(WorkFormat.Hybrid, v.Facts.Format);
        Assert.False(v.Reading.Quotes.ContainsKey("format"));
        Assert.True(v.Reading.Quotes.ContainsKey("workDays"));

        Assert.Equal(HttpStatusCode.NotFound, (await other.PostJson($"/api/vacancies/{id}/read", new { })).StatusCode);
        var brief = (await Read<VacancyDetailsDto>(await client.PostJson("/api/vacancies", new { title = "Clerk", url = "https://a.test/2", description = "Haifa" }))).Vacancy.Id;
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostJson($"/api/vacancies/{brief}/read", new { })).StatusCode);
        app.Analyzer.Json = _ => "no json";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostJson($"/api/vacancies/{id}/read", new { })).StatusCode);
    }

    [Fact]
    public async Task The_schedule_reads_before_the_message_and_the_queue_reads_the_rest()
    {
        const long chat = 777002;
        VacancyReader.Wait = TimeSpan.Zero;
        var client = await app.ClientFor(CrmApp.Viewer);
        var userId = await app.UserId(CrmApp.Viewer);
        await app.WithDb(async db => (await db.Users.FindAsync(userId))!.TelegramChatId = chat);
        string Jobs(params int[] ids) => JsonSerializer.Serialize(new { jobs = ids.Select(i => new { url = $"https://remotive.com/remote-jobs/{i}", title = $"Chat {i}", company_name = $"C{i}", publication_date = "2026-12-24T10:00:00", candidate_required_location = "Worldwide", description = i == 2 ? Long.Replace("18:00-22:00", "08:00-12:00") : Long }) });
        app.Boards.Answers["https://remotive.com/"] = Jobs(1, 2);
        // The second one turns out to be in the morning
        app.Analyzer.Json = user => user.Contains("Chat 2") ? Answer("08:00").Replace("18:00-22:00", "08:00-12:00").Replace("\"22:00\"", "\"12:00\"") : Answer();
        var profile = await Read<JobProfileDto>(await client.PostJson("/api/vacancies/profiles", new
        {
            name = "Evening", criteria = new { free = new[] { new { days = new[] { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday" }, from = "17:00", to = "23:00" } }, formats = new[] { "Remote" }, rules = new { Schedule = new { level = "Required" }, Format = new { level = "Required" } } }, search = new { auto = true, sources = new[] { "Remotive" } },
        }));
        Assert.True(profile.Search.Read);
        await With(s => s.GetRequiredService<VacancySearch>().RunDueAsync(DateTime.UtcNow, default));
        var run = Assert.Single(await Read<List<JobSearchRunDto>>(await client.GetAsync("/api/vacancies/searches")));
        Assert.Equal((2, 2, 1), (run.Report.Added, run.Report.Read, run.Report.ReadNotFitting));
        Assert.Contains("Новые вакансии: 1", app.Telegram.To(chat).Single());

        // The limit is used up: the vacancy waits and is read later
        app.Analyzer.OutOfLimit.UnionWith(app.Analyzer.Models);
        app.Analyzer.OutOfLimit.Add(app.Analyzer.DefaultModel);
        var id = Guid.Empty;
        await app.WithDb(async db =>
        {
            var v = await db.Vacancies.FirstAsync(v => v.UserId == userId);
            (id, v.Reading, v.ReadWanted) = (v.Id, new(), false);
        });
        Assert.Equal(1, (await Read<ReadAllDto>(await client.PostJson("/api/vacancies/read-all", new { }))).Waiting);
        var now = DateTime.UtcNow;
        Assert.Equal(0, await With(s => s.GetRequiredService<VacancyReader>().ReadWaitingAsync(now, 5, default)));
        app.Analyzer.OutOfLimit.Clear();
        Assert.Equal(0, await With(s => s.GetRequiredService<VacancyReader>().ReadWaitingAsync(now.AddMinutes(5), 5, default)));
        Assert.Equal(1, await With(s => s.GetRequiredService<VacancyReader>().ReadWaitingAsync(now.AddMinutes(16), 5, default)));
        Assert.False((await Read<VacancyDetailsDto>(await client.GetAsync($"/api/vacancies/{id}"))).Vacancy.ReadWanted);

        // Three answers that cannot be read, and it is left alone
        app.Analyzer.Json = _ => "?";
        await app.WithDb(async db => { var v = await db.Vacancies.FirstAsync(v => v.Id == id); (v.Reading, v.ReadWanted) = (new(), true); });
        for (var i = 0; i < 3; i++) await With(s => s.GetRequiredService<VacancyReader>().ReadWaitingAsync(now.AddMinutes(20 + i), 5, default));
        var left = (await Read<VacancyDetailsDto>(await client.GetAsync($"/api/vacancies/{id}"))).Vacancy;
        Assert.Equal((false, 3), (left.ReadWanted, left.Reading.Tries));
        Assert.NotNull(left.Reading.Problem);
    }
}
