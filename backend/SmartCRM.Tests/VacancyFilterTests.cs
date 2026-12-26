using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartCRM.API.Controllers;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.Tests;

public class VacancyFilterTests
{
    private static readonly DateTime Now = new(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);
    private static readonly JobCriteria Mine = new()
    {
        TimeZone = "Asia/Jerusalem", Country = "Israel", Free = [new() { Days = [DayOfWeek.Monday], From = "17:00", To = "23:00" }],
        Languages = [new() { Language = "Hebrew", Written = LanguageLevel.Native, Spoken = LanguageLevel.Native }],
    };
    private static readonly VacancyFacts Full = new()
    {
        Title = "Support clerk", Company = "Acme", Source = "JobMaster", City = "חולון, תל אביב יפו", Format = WorkFormat.Office, Employment = EmploymentKind.FullTime, Description = "Phones and Excel",
        SalaryFrom = 45, Currency = "ILS", SalaryPer = PayPeriod.Hour, ExperienceYears = 2, PostedOn = new(2026, 12, 24), EmployerCountry = "Israel", FromMyCountry = true,
        WorkDays = [DayOfWeek.Monday], WorkFrom = "08:00", WorkTo = "16:00", WorkTimeZone = "Asia/Jerusalem", Languages = [new() { Language = "Hebrew", Written = LanguageLevel.Fluent, Spoken = LanguageLevel.Fluent }],
    };
    private static bool Passes(VacancyFilter f, VacancyFacts v) => f.Matcher(Mine, Now)(new Vacancy { Facts = v, CreatedAt = Now });

    [Fact]
    public void Each_filter_keeps_what_matches_and_what_is_not_stated_when_asked()
    {
        var silent = new VacancyFacts { Title = "Job" };
        (VacancyFilter Yes, VacancyFilter No)[] pairs =
        [
            (new() { Formats = [WorkFormat.Office] }, new() { Formats = [WorkFormat.Remote, WorkFormat.Hybrid] }),
            (new() { Employment = [EmploymentKind.FullTime] }, new() { Employment = [EmploymentKind.PartTime] }),
            (new() { City = "תל אביב" }, new() { City = "חיפה" }),
            // 45 an hour is 7,800 a month
            (new() { PayFrom = 7800 }, new() { PayFrom = 7801 }),
            (new() { ExperienceMax = 2 }, new() { ExperienceMax = 1 }),
        ];
        foreach (var (yes, no) in pairs)
        {
            Assert.True(Passes(yes, Full)); Assert.True(Passes(yes with { Unstated = false }, Full));
            Assert.False(Passes(no, Full));
            Assert.True(Passes(no, silent)); Assert.False(Passes(no with { Unstated = false }, silent));
        }
        Assert.True(Passes(new() { MyLanguages = true, MyCountry = true, Unstated = false }, Full));
        Assert.False(Passes(new() { MyHours = true }, Full));
        Assert.True(Passes(new() { MyHours = true, Unstated = false }, Full with { WorkFrom = "17:00", WorkTo = "22:00" }));
        Assert.False(Passes(new() { MyLanguages = true }, Full with { Languages = [new() { Language = "French", Written = LanguageLevel.Fluent }] }));
        // Without a profile there is nobody to compare with
        Assert.True(new VacancyFilter { MyHours = true, MyLanguages = true, MyCountry = true, Unstated = false }.Matcher(null, Now)(new Vacancy { Facts = silent }));

        Assert.True(Passes(new() { Words = "excel ACME", Sources = ["JobMaster"], Days = 2 }, Full));
        Assert.False(Passes(new() { Words = "excel word" }, Full));
        Assert.False(Passes(new() { Sources = ["AllJobs"] }, Full));
        Assert.False(Passes(new() { Days = 1 }, Full));
        Assert.True(Passes(new() { Days = 0 }, silent)); // came today
    }
}

/// <summary>The list with filters, saving everything, and deleting what is old.</summary>
public class VacancyListTests(CrmApp app) : IClassFixture<CrmApp>
{
    private static async Task<T> Read<T>(HttpResponseMessage res)
    {
        var text = await res.Content.ReadAsStringAsync();
        Assert.True(res.IsSuccessStatusCode, text);
        return JsonSerializer.Deserialize<T>(text, FactsJson.Options)!;
    }
    private static async Task<VacancyPageDto> Find(HttpClient client, object request) => await Read<VacancyPageDto>(await client.PostJson("/api/vacancies/find", request));

    [Fact]
    public async Task Everything_is_saved_and_the_user_filters_it()
    {
        var client = await app.ClientFor(CrmApp.Admin);
        app.Boards.Answers["https://remotive.com/"] = JsonSerializer.Serialize(new
        {
            jobs = new[] { (1, "Support Agent", "Worldwide", 1), (2, "Support Lead", "USA", 2), (3, "Welder", "Worldwide", 3), (4, "Old support", "Worldwide", 40) }.Select(j => new
            {
                url = $"https://remotive.com/remote-jobs/{j.Item1}", title = j.Item2, company_name = $"Company {j.Item1}", category = "Customer Service", job_type = "full_time",
                publication_date = DateTime.UtcNow.AddDays(-j.Item4).ToString("s"), candidate_required_location = j.Item3, description = "Text",
            }),
        });
        var profile = await Read<JobProfileDto>(await client.PostJson("/api/vacancies/profiles", new
        {
            name = "Support", criteria = new { occupations = new[] { "support" }, rules = new { FromMyCountry = new { level = "Required" } } }, search = new { maxNew = 1, sources = new[] { "Remotive" } },
        }));
        Assert.True(profile.Search.SaveAll);
        var run = await Read<JobSearchRunDto>(await client.PostJson($"/api/vacancies/profiles/{profile.Id}/search", new { }));
        // One is for the USA only, one is another profession: saved all the same; the old one would be deleted at once
        Assert.Equal((3, 2, 0, 1), (run.Report.Added, run.Report.NotFitting, run.Report.LeftOut, run.Report.Old));

        var page = await Find(client, new { });
        Assert.Equal((VacancyStage.Found, 3, 30), (page.Stage, page.Total, page.KeepDays));
        Assert.Equal(["Support Agent", "Support Lead", "Welder"], page.Vacancies.Select(v => v.Facts.Title)); // the newest first
        Assert.Equal(1, page.Groups["No"]);
        Assert.Equal(new SourceCountDto("Remotive", 3), Assert.Single(page.Sources));
        var one = await Find(client, new { take = 1, filter = new { groups = new[] { "Fits", "Clarify" }, words = "support" } });
        Assert.Equal((1, 1, "Support Agent"), (one.Total, one.Vacancies.Count, one.Vacancies[0].Facts.Title));

        // The short list: no level above his, and an advantage. The rest stays under "All"
        Assert.Equal(0, page.Recommended);
        await Read<JobProfileDto>(await client.PutJson($"/api/vacancies/profiles/{profile.Id}", new { name = "Support", criteria = new { levels = new[] { "Junior" }, chances = Array.Empty<string>(), occupations = new[] { "support" }, rules = new { FromMyCountry = new { level = "Required" } } } }));
        var best = await Find(client, new { filter = new { recommended = true } });
        Assert.Equal((1, 1, 3), (best.Total, best.Recommended, best.Stages["Found"]));
        Assert.Equal("Support Agent", best.Vacancies[0].Facts.Title);
        Assert.Equal(3, (await Find(client, new { })).Total);

        // A change is seen although the list is kept in memory; a link opens its vacancy whatever the filter
        var lead = page.Vacancies[1].Id;
        await Read<VacancyDetailsDto>(await client.PostJson($"/api/vacancies/{lead}/status", new { status = "Applied" }));
        page = await Find(client, new { filter = new { words = "nothing like this" }, open = lead });
        Assert.Equal((VacancyStage.Applied, lead), (page.Stage, Assert.Single(page.Vacancies).Id));
        Assert.Equal((2, 1), (page.Stages["Found"], page.Stages["Applied"]));

        var other = await app.ClientFor(CrmApp.Manager);
        Assert.Equal(0, (await Find(other, new { open = lead })).Total);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostJson("/api/vacancies/find", new { profileId = profile.Id })).StatusCode);
    }

    [Fact]
    public async Task Old_vacancies_nobody_touched_are_deleted()
    {
        var client = await app.ClientFor(CrmApp.Viewer);
        var userId = await app.UserId(CrmApp.Viewer);
        var now = DateTime.UtcNow;
        await app.WithDb(async db =>
        {
            Vacancy Add(string title, int days, string by, bool byUser = false)
            {
                var v = new Vacancy { UserId = userId, AddedBy = by, CreatedAt = now.AddDays(-days) };
                VacancyRules.SetFacts(v, new VacancyFacts { Title = title });
                db.Vacancies.Add(v);
                db.VacancyEvents.Add(VacancyRules.Note(v, VacancyEventKind.Added, "", by, byUser));
                return v;
            }
            Add("old", 31, VacancySearch.Author);
            db.VacancyEvents.Add(VacancyRules.Note(Add("old, read by a model", 31, "Claude"), VacancyEventKind.Changed, "pay", "AI, Groq", byUser: false));
            Add("new", 29, VacancySearch.Author);
            Add("mine", 31, "Me", byUser: true);
            Add("considered", 31, VacancySearch.Author).Status = VacancyStatus.Considering;
            db.VacancyEvents.Add(VacancyRules.Note(Add("commented", 31, VacancySearch.Author), VacancyEventKind.Comment, "!", "Me", byUser: true));
            db.VacancyEvents.Add(VacancyRules.Note(Add("changed by an assistant", 31, VacancySearch.Author), VacancyEventKind.Changed, "next step", "Claude", byUser: false));
            Add("with a letter", 31, VacancySearch.Author).Application = new() { Letter = "Hello" };
            Add("analyzed", 31, VacancySearch.Author).Analysis = new() { At = now };
            await Task.CompletedTask;
        });
        async Task<int> Delete()
        {
            using var scope = app.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<VacancySearch>().DeleteOldAsync(null, now, default);
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutJson("/api/vacancies/keep-days", new { days = -1 })).StatusCode);
        await client.PutJson("/api/vacancies/keep-days", new { days = 0 });
        Assert.Equal(0, await Delete());
        await client.PutJson("/api/vacancies/keep-days", new { days = 30 });
        Assert.Equal(2, await Delete());
        Assert.Equal(["analyzed", "changed by an assistant", "commented", "considered", "mine", "new", "with a letter"], (await Find(client, new { })).Vacancies.Select(v => v.Facts.Title).Order());
    }
}
