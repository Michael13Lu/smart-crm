using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SmartCRM.API.Controllers;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.Tests;

public sealed class FakeWebSearch : IWebSearch
{
    public bool IsReady { get; set; }
    public List<WebPage> Pages { get; } = [];
    public HttpStatusCode? Fails { get; set; }
    public List<string> Asked { get; } = [];
    public Task<List<WebPage>> SearchAsync(string query, IReadOnlyList<string> domains, CancellationToken ct)
    {
        Asked.Add(query);
        return Fails is { } code ? throw new HttpRequestException("no", null, code) : Task.FromResult(Pages.ToList());
    }
}

public class WebVacanciesParsingTests
{
    private static readonly DateOnly Today = new(2026, 12, 26);

    [Fact]
    public void Only_pages_of_one_fresh_vacancy_are_taken()
    {
        var pages = TavilySearch.Parse("""
            {"results":[
             {"title":"דרושים » סטודנטים » שירות בצ'אט משמרות 24 /7","url":"https://www.alljobs.co.il/m/p/jobs/8720807","content":"משמרת ערב 13:00-21:00","published_date":"2026-12-20T10:00:00Z"},
             {"title":"same","url":"https://www.alljobs.co.il/Search/UploadSingle.aspx?JobID=8720807&x=1","content":"","published_date":null},
             {"title":"www.alljobs.co.il","url":"https://www.alljobs.co.il/m/p/jobs/2","content":"# נציג תמיכה\nעבודה מהבית"},
             {"title":"www.alljobs.co.il","url":"https://www.alljobs.co.il/m/p/jobs/3","content":""},
             {"title":"Old","url":"https://www.alljobs.co.il/m/p/jobs/4","content":"x","published_date":"2026-11-01"},
             {"title":"דרושים תמיכה טכנית","url":"https://www.jobmaster.co.il/jobs/q-1/?jobtype=7","content":"list"},
             {"title":"Clerk | JobMaster","url":"https://www.jobmaster.co.il/jobs/checknum.asp?key=77","content":"x"},
             {"title":"Someone's","url":"https://www.drushim.co.il/job/123/ab/","content":"x"},
             {"title":"Dev","url":"https://www.comeet.com/jobs/acme/12.34/dev/AB.123?utm_source=x","content":"x"}]}
            """);
        var (found, notOne, old, _) = WebVacancies.Vacancies(pages, Today);
        // A list, a page without a title, and a site that forbids programs
        Assert.Equal((4, 3, 1), (found.Count, notOne, old));
        Assert.Equal(["שירות בצ'אט משמרות 24 /7", "נציג תמיכה", "Clerk", "Dev"], found.Select(f => f.Facts.Title));
        Assert.Equal("https://www.alljobs.co.il/Search/UploadSingle.aspx?JobID=8720807", found[0].Facts.Url);
        Assert.Equal("https://www.comeet.com/jobs/acme/12.34/dev/AB.123", found[3].Facts.Url);
        Assert.Equal(["AllJobs", "AllJobs", "JobMaster", "Comeet"], found.Select(f => f.Facts.Source));
        // The engine's guess is not the day of publishing
        Assert.All(found, f => Assert.Null(f.Facts.PostedOn));
        Assert.Contains("2026-12-20", found[0].Facts.Description);
        Assert.Contains("not known", found[1].Facts.Description);
        Assert.DoesNotContain(WebVacancies.Domains, d => d.Contains("drushim") || d.Contains("homeless") || d.Contains("linkedin"));
    }

    [Fact]
    public void An_AllJobs_page_gives_only_its_own_vacancy()
    {
        static WebPage P(int id, string title, string text) => new($"{title} | AllJobs | משרה {id}", $"https://www.alljobs.co.il/Search/UploadSingle.aspx?JobID={id}", text, Today);
        var (found, notOne, _, closed) = WebVacancies.Vacancies(
        [
            P(1, "דרושים Part-Time Coordinator - US market בתל אביב יפו", "אירעה שגיאה בשליחת פרטיך למשרה 14/12/2026 Part-Time Coordinator - US market חברה חסויה completely from home. US hours [...] האם תרצה 2 ימים מנהל /ת חשבונות 09:00-13:00"),
            P(2, "דרושים Customer Success Manager בתל אביב יפו", "נציג /ת תמיכה (עבודה מהבית) משרה מלאה"),
            P(3, "דרושים ניהול חנות מטורפת! 13K! בהרצליה", "6 ימים משרה זו סומנה ע\"י המעסיק כלא אקטואלית יותר ניהול חנות מטורפת! 13K! מיקום המשרה"),
            P(4, "דרושים נציג בנק בחולון", "נציג בנק משמרת ערב משרות דומות שיכולות לעניין אותך משרה זו סומנה ע\"י המעסיק כלא אקטואלית יותר טבח"),
            new("Cook", "https://boards.greenhouse.io/x/jobs/5", "x", Today),
        ], Today);
        Assert.Equal((1, 1), (notOne, closed));
        Assert.Equal(["Part-Time Coordinator - US market", "Customer Success Manager בתל אביב יפו", "נציג בנק"], found.Select(f => f.Facts.Title));
        Assert.StartsWith("Part-Time Coordinator - US market חברה חסויה completely from home. US hours\n", found[0].Facts.Description);
        Assert.DoesNotContain("09:00", found[0].Facts.Description);
        // The text is about another vacancy: nothing is told, and AI has nothing to read
        Assert.DoesNotContain("נציג", found[1].Facts.Description);
        Assert.False(VacancyReader.HasText(found[1].Facts));
        Assert.True(VacancyReader.HasText(found[0].Facts));
        Assert.StartsWith("נציג בנק משמרת ערב\n", found[2].Facts.Description);
    }

    [Fact]
    public void Queries_come_from_the_user_or_from_the_profile()
    {
        static List<string> Of(JobCriteria c, params string[] own) => WebVacancies.Queries(new JobProfile { Criteria = c, Search = new() { WebQueries = [.. own] } });
        Assert.Equal(["mine"], Of(new() { Country = "Israel" }, "mine"));
        Assert.Empty(Of(new() { Country = "Spain" }));
        Assert.Equal(["דרושים QA עבודה מהבית"], Of(new() { Country = "Israel", Occupations = ["QA"] }));
        Assert.Equal(["דרושים QA Holon"], Of(new() { Country = "Israel", Occupations = ["QA"], Formats = [WorkFormat.Office], Cities = ["Holon"] }));
        var evening = Of(new() { Country = "Israel", Languages = [new() { Language = "Russian" }] });
        Assert.Contains(evening, q => q.Contains("משמרת ערב"));
        Assert.Contains(evening, q => q.Contains("רוסית"));
    }

    [Fact]
    public async Task The_free_limit_is_kept()
    {
        var web = new FakeWebSearch { IsReady = true };
        var search = new WebVacancies(web, NullLogger<WebVacancies>.Instance);
        JobProfile P(int n) => new() { Search = new() { WebQueries = [.. Enumerable.Range(0, 8).Select(i => $"q{n}-{i}")] } };
        var now = new DateTime(2026, 12, 26, 8, 0, 0, DateTimeKind.Utc);
        await search.SearchAsync(P(0), now, default);
        await search.SearchAsync(P(0), now.AddHours(1), default); // the same words are not asked again so soon
        Assert.Equal(8, web.Asked.Count);
        for (var n = 1; n < 4; n++) await search.SearchAsync(P(n), now, default);
        Assert.Equal(WebVacancies.MaxADay, web.Asked.Count);
        Assert.Contains("wait for tomorrow", (await search.SearchAsync(P(9), now, default)).Note);
        await search.SearchAsync(P(9), now.AddDays(1), default);
        Assert.Equal(WebVacancies.MaxADay + 8, web.Asked.Count);
    }
}

public class WebVacanciesTests(CrmApp app) : IClassFixture<CrmApp>
{
    [Fact]
    public async Task A_search_saves_what_the_web_knows_and_says_what_failed()
    {
        var client = await app.ClientFor(CrmApp.Admin);
        async Task<T> Read<T>(HttpResponseMessage res)
        {
            var text = await res.Content.ReadAsStringAsync();
            Assert.True(res.IsSuccessStatusCode, text);
            return JsonSerializer.Deserialize<T>(text, FactsJson.Options)!;
        }
        app.Web.Pages.Add(new("Evening chat", "https://www.alljobs.co.il/m/p/jobs/1", "משמרת ערב", null));
        var profile = await Read<JobProfileDto>(await client.PostJson("/api/vacancies/profiles", new { name = "Web", criteria = new { country = "Israel" }, search = new { sources = new[] { VacancySources.Web }, webQueries = new[] { " a ", "b" } } }));
        Assert.Equal(["a", "b"], profile.Search.WebQueries);
        async Task<JobSearchReport> Search() => (await Read<JobSearchRunDto>(await client.PostJson($"/api/vacancies/profiles/{profile.Id}/search", new { }))).Report;

        Assert.Contains("not switched on", Assert.Single((await Search()).Sources).Note);
        app.Web.IsReady = true;
        app.Web.Fails = HttpStatusCode.TooManyRequests;
        Assert.Contains("used up", Assert.Single((await Search()).Sources).Error);
        app.Web.Fails = null;
        Assert.Equal(1, (await Search()).Added);
        var again = await Search();
        Assert.Equal((0, 1), (again.Added, again.AlreadySaved));

        foreach (var bad in new[] { Enumerable.Range(0, 9).Select(i => $"q{i}").ToArray(), [new string('x', 201)] })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PutJson($"/api/vacancies/profiles/{profile.Id}", new { name = "Web", search = new { webQueries = bad } })).StatusCode);
        Assert.True((await Read<VacancySourcesDto>(await client.GetAsync("/api/vacancies/sources"))).WebReady);
    }
}
