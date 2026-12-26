using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using SmartCRM.API.Controllers;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.Tests;

/// <summary>Find job through the site and through the assistants' functions. Names start with Mcp… where only assistants act.</summary>
public class VacancyTests(CrmApp app) : IClassFixture<CrmApp>
{
    private record CreatedToken(string Token);

    // Records with "null = not stated" are read the way they are stored
    private static async Task<T> Read<T>(HttpResponseMessage res)
    {
        var text = await res.Content.ReadAsStringAsync();
        Assert.True(res.IsSuccessStatusCode, text);
        return JsonSerializer.Deserialize<T>(text, FactsJson.Options)!;
    }

    private async Task<HttpClient> Key(HttpClient owner, string name, bool jobs = true)
    {
        var made = await (await owner.PostJson("/api/tokens", new { name, rights = new { jobs } })).Read<CreatedToken>();
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", made.Token);
        return client;
    }

    private static async Task<(string Text, bool IsError)> Call(HttpClient c, string tool, object arguments)
    {
        var message = JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name = tool, arguments } });
        var res = await c.PostAsync("/mcp", new StringContent(message, Encoding.UTF8, "application/json"));
        var result = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement.GetProperty("result");
        return (result.GetProperty("content")[0].GetProperty("text").GetString()!, result.GetProperty("isError").GetBoolean());
    }

    private static async Task<JsonElement> Ok(HttpClient c, string tool, object arguments)
    {
        var (text, failed) = await Call(c, tool, arguments);
        Assert.False(failed, text);
        return JsonDocument.Parse(text).RootElement;
    }

    private static async Task<string> Fails(HttpClient c, string tool, object arguments)
    {
        var (text, failed) = await Call(c, tool, arguments);
        Assert.True(failed, text);
        return text;
    }

    [Fact]
    public async Task A_vacancy_goes_through_its_stages_with_a_history_and_stays_private()
    {
        var owner = await app.ClientFor(CrmApp.Viewer); // a job search is anyone's own, not only a manager's
        var other = await app.ClientFor(CrmApp.Admin);
        var url = $"https://jobs.test/{Guid.NewGuid():N}";
        var facts = new { title = " Support engineer ", company = "Acme", url, salaryFrom = 60, currency = "ils", workDays = new[] { "Monday" }, workFrom = "18:00", workTo = "22:00" };
        var made = await Read<VacancyDetailsDto>(await owner.PostJson("/api/vacancies", facts));
        var id = made.Vacancy.Id;
        Assert.Equal(("Support engineer", "ILS", VacancyStatus.New), (made.Vacancy.Facts.Title, made.Vacancy.Facts.Currency, made.Vacancy.Status));
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostJson("/api/vacancies", new { title = "Another", url = url + "?utm_source=a" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostJson("/api/vacancies", new { title = "support ENGINEER", company = "acme" })).StatusCode);

        await Read<VacancyDetailsDto>(await owner.PutJson($"/api/vacancies/{id}", facts)); // nothing new, nothing written down
        await Read<VacancyDetailsDto>(await owner.PutJson($"/api/vacancies/{id}", new { title = "Support engineer", company = "Acme", url, salaryFrom = 70, currency = "ILS" }));
        await Read<VacancyDetailsDto>(await owner.PostJson($"/api/vacancies/{id}/status", new { status = "Applied" }));
        var after = await Read<VacancyDetailsDto>(await owner.PostJson($"/api/vacancies/{id}/comments", new { text = "Wrote to HR" }));
        Assert.Equal(["Wrote to HR", "New → Applied", "work days, work from, work to, salary from", ""], after.History.Select(h => h.Text));
        Assert.Equal(VacancyStatus.Applied, after.Vacancy.Status);

        Assert.DoesNotContain(await Read<List<VacancyDto>>(await other.GetAsync("/api/vacancies")), v => v.Id == id);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/vacancies/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostJson($"/api/vacancies/{id}/status", new { status = "Offer" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync($"/api/vacancies/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.CreateClient().GetAsync("/api/vacancies")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/vacancies/{id}")).StatusCode);
    }

    [Fact]
    public async Task Wrong_values_are_refused_and_do_not_spoil_the_list()
    {
        var owner = await app.ClientFor(CrmApp.Manager);
        foreach (var bad in new object[]
                 {
                     new { title = " " }, new { title = "x", url = "javascript:alert(1)" }, new { title = "x", workFrom = "25:00" }, new { title = "x", workTimeZone = "Moon/Base" }, new { title = "x", salaryFrom = 5, salaryTo = 4 },
                     new { title = "x", format = 99 }, new { title = "x", format = "Submarine" }, new { title = "x", currency = "shekel" }, new { title = "x", hoursPerWeek = 200 }, new { title = new string('a', 301) },
                 })
            Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostJson("/api/vacancies", bad)).StatusCode);
        foreach (var bad in new object[]
                 {
                     new { name = "" }, new { name = "x", criteria = new { timeZone = "nowhere" } }, new { name = "x", criteria = new { free = new[] { new { days = Array.Empty<string>(), from = "10:00", to = "11:00" } } } },
                     new { name = "x", criteria = new { hoursMin = 50, hoursMax = 20 } }, new { name = "x", criteria = new { rules = new { Salary = new { level = "Required", weight = 9 } } } },
                 })
            Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostJson("/api/vacancies/profiles", bad)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/vacancies")).StatusCode);
    }

    [Fact]
    public async Task Vacancies_are_sorted_by_the_profile_they_suit_best()
    {
        var owner = await app.ClientFor(CrmApp.Admin);
        var evening = await Read<JobProfileDto>(await owner.PostJson("/api/vacancies/profiles", new
        {
            name = "Evenings, any profession",
            criteria = new { free = new[] { new { days = new[] { "Monday", "Tuesday" }, from = "17:00", to = "01:00" } }, rules = new { Schedule = new { level = "Required", weight = 5 } } },
        }));
        var office = await Read<JobProfileDto>(await owner.PostJson("/api/vacancies/profiles", new { name = "Office", criteria = new { formats = new[] { "Office" }, rules = new { Format = new { level = "Required" } } } }));
        async Task<Guid> Add(object facts) => (await Read<VacancyDetailsDto>(await owner.PostJson("/api/vacancies", facts))).Vacancy.Id;
        var day = await Add(new { title = "Day shift", workDays = new[] { "Monday" }, workFrom = "09:00", workTo = "17:00", workTimeZone = "Asia/Jerusalem", format = "Remote" });
        var silent = await Add(new { title = "Says nothing", format = "Remote" });
        var good = await Add(new { title = "Cleaner, evenings", workDays = new[] { "Monday" }, workFrom = "18:00", workTo = "22:00", workTimeZone = "Asia/Jerusalem", format = "Hybrid" });

        async Task<List<VacancyDto>> List(Guid? profile = null) => (await Read<List<VacancyDto>>(await owner.GetAsync($"/api/vacancies?profileId={profile}"))).Where(v => v.Id == day || v.Id == silent || v.Id == good).ToList();
        Assert.Equal([(good, FitGroup.Fits), (silent, FitGroup.Clarify), (day, FitGroup.No)], (await List(evening.Id)).Select(v => (v.Id, v.Fit!.Group)));
        Assert.All(await List(office.Id), v => Assert.Equal(FitGroup.No, v.Fit!.Group));
        Assert.Equal("Evenings, any profession", (await List())[0].Fit!.ProfileName);

        var viewer = await app.ClientFor(CrmApp.Viewer);
        Assert.Empty(await Read<List<JobProfileDto>>(await viewer.GetAsync("/api/vacancies/profiles")));
        Assert.Equal(HttpStatusCode.NotFound, (await viewer.GetAsync($"/api/vacancies?profileId={evening.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await viewer.PutJson($"/api/vacancies/profiles/{evening.Id}", new { name = "Mine" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/vacancies/profiles/{office.Id}")).StatusCode);
    }

    [Fact]
    public async Task Assistants_bring_vacancies_and_keep_profiles_only_with_the_right()
    {
        var owner = await app.ClientFor(CrmApp.Manager);
        var gpt = await Key(owner, "ChatGPT");
        var reader = await Key(owner, "Reader", jobs: false);
        Assert.Contains("may not", await Fails(reader, "add_vacancies", new { vacancies = new[] { new { title = "x" } } }));
        Assert.Contains("may not", await Fails(reader, "save_job_profile", new { name = "x" }));

        var profile = (await Ok(gpt, "save_job_profile", new { name = "Evenings", criteria = new { free = new[] { new { days = new[] { "Sunday", "Monday" }, from = "17:00", to = "01:00" } }, formats = new[] { "Remote" }, rules = new { Schedule = new { level = "Required" } } } })).GetProperty("profile");
        var pid = profile.GetProperty("id").GetString()!;
        Assert.False((await Ok(gpt, "save_job_profile", new { name = "evenings" })).GetProperty("saved").GetBoolean());
        // Only what is given changes
        var changed = (await Ok(gpt, "save_job_profile", new { id = pid, criteria = new { salaryMin = 60 } })).GetProperty("profile").GetProperty("criteria");
        Assert.Equal((60, 1, "Remote"), (changed.GetProperty("salaryMin").GetInt32(), changed.GetProperty("free").GetArrayLength(), changed.GetProperty("formats")[0].GetString()));
        Assert.Contains("wrong name or value", await Fails(gpt, "save_job_profile", new { id = pid, criteria = new { colour = "red" } }));

        var set = (await Ok(gpt, "save_job_profile", new { id = pid, search = new { times = new[] { "20:00" }, sources = new[] { "Remotive" } } })).GetProperty("profile").GetProperty("search");
        Assert.Equal(("20:00", 10), (set.GetProperty("times")[0].GetString(), set.GetProperty("maxNew").GetInt32()));
        Assert.Contains("may not", await Fails(reader, "run_job_search", new { profileId = pid }));
        var searched = await Ok(gpt, "run_job_search", new { profileId = pid });
        Assert.Contains("503", searched.GetProperty("report").GetProperty("sources")[0].GetProperty("error").GetString());
        Assert.Equal(1, (await Ok(reader, "list_job_searches", new { })).GetProperty("searches").GetArrayLength());

        var link = $"https://jobs.test/{Guid.NewGuid():N}";
        var answer = await Ok(gpt, "add_vacancies", new
        {
            vacancies = new object[]
            {
                new { title = "Night support", url = link, source = "AllJobs", format = "Remote", workDays = new[] { "Monday" }, workFrom = "10:00", workTo = "18:00", workTimeZone = "America/New_York" },
                new { title = "The same", url = link + "/?utm_medium=mail", source = "Telegram" },
                new { title = "No link", source = "Telegram" },
                new { title = "Bad", url = link + "x", source = "AllJobs", format = "Moon" },
            },
        });
        Assert.Equal((1, 1, 2), (answer.GetProperty("added").GetInt32(), answer.GetProperty("alreadySaved").GetInt32(), answer.GetProperty("notAdded").GetInt32()));
        var results = answer.GetProperty("results");
        Assert.Equal("Fits", results[0].GetProperty("fit").GetString());
        Assert.Contains("url and source", results[2].GetProperty("error").GetString());
        Assert.Contains("format", results[3].GetProperty("error").GetString());
        var id = results[0].GetProperty("id").GetString()!;

        await Ok(gpt, "update_vacancy", new { id, status = "applied", comment = "He sent the CV", salaryFrom = 70, currency = "ILS", salaryPer = "Hour", workDays = (string[]?)null });
        Assert.False((await Ok(gpt, "update_vacancy", new { id, status = "Applied" })).GetProperty("saved").GetBoolean());
        var full = await Ok(reader, "get_vacancy", new { id });
        Assert.Equal("Applied", full.GetProperty("status").GetString());
        Assert.False(full.GetProperty("facts").TryGetProperty("workDays", out _));
        Assert.Equal(["Comment", "Status", "Changed", "Added"], full.GetProperty("history").EnumerateArray().Select(h => h.GetProperty("kind").GetString()).Order(Comparer<string?>.Create((a, b) => Rank(a) - Rank(b))));
        Assert.Contains(full.GetProperty("fits")[0].GetProperty("checks").EnumerateArray(), c => c.GetProperty("criterion").GetString() == "Schedule" && c.GetProperty("answer").GetString() == "Unknown");

        var listed = await Ok(reader, "list_vacancies", new { query = "night support", profileId = pid });
        Assert.Equal("Clarify", listed.GetProperty("vacancies")[0].GetProperty("fit").GetProperty("group").GetString());
        await Ok(gpt, "update_vacancy", new { id, closed = true });
        Assert.Equal(0, (await Ok(reader, "list_vacancies", new { query = "night support" })).GetProperty("total").GetInt32());
        Assert.Equal(1, (await Ok(reader, "list_vacancies", new { query = "night support", includeClosed = true })).GetProperty("total").GetInt32());

        // Another user's assistant sees nothing of it, and Find work is not touched
        var stranger = await Key(await app.ClientFor(CrmApp.Viewer), "Muse");
        Assert.Contains("No vacancy", await Fails(stranger, "get_vacancy", new { id }));
        Assert.Contains("No vacancy", await Fails(stranger, "update_vacancy", new { id, status = "Skipped" }));
        Assert.Contains("No profile", await Fails(stranger, "save_job_profile", new { id = pid, name = "Mine now" }));
        Assert.DoesNotContain("Night support", (await Call(reader, "search_find_work", new { })).Text);

        static int Rank(string? kind) => Array.IndexOf(["Comment", "Status", "Changed", "Added"], kind);
    }
}
