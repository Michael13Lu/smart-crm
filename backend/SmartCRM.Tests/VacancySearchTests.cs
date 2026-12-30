using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartCRM.API.Controllers;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.Tests;

/// <summary>What the job boards and alert emails give (trimmed samples of the boards' own answers), and the schedule.</summary>
public class VacancySourceTests
{
    private static bool? From(string country, string title, params string[]? regions) => VacancySources.TakesPeopleFrom(country, new(new VacancyFacts { Title = title }, regions));

    [Fact]
    public void Boards_are_read_with_only_what_they_state()
    {
        var h = VacancySources.Himalayas("""
            {"jobs":[{"title":"Support Agent","companyName":"Acme","employmentType":"Part Time","minSalary":15,"maxSalary":20,"salaryPeriod":"hourly","currency":"USD","locationRestrictions":[],
            "categories":["Customer-Support"],"description":"<p>Chats &amp; emails</p>","pubDate":1798265390,"applicationLink":"https://himalayas.app/companies/acme/jobs/support?utm_source=api"},
            {"title":"Clerk","companyName":"B","employmentType":"Full Time","minSalary":null,"salaryPeriod":"annual","locationRestrictions":["United States"],"pubDate":1,"applicationLink":"https://himalayas.app/x"}]}
            """);
        var f = h[0].Facts;
        Assert.Equal(("Support Agent", "Acme", "Chats & emails", "Customer Support", EmploymentKind.PartTime), (f.Title, f.Company, f.Description, f.Occupation, f.Employment));
        Assert.Equal((15m, 20m, "USD", PayPeriod.Hour, new DateOnly(2026, 12, 26)), (f.SalaryFrom, f.SalaryTo, f.Currency, f.SalaryPer, f.PostedOn));
        Assert.Null(f.Languages);
        Assert.True(VacancySources.TakesPeopleFrom("Israel", h[0]));
        Assert.False(VacancySources.TakesPeopleFrom("Israel", h[1]));
        Assert.Null(h[1].Facts.SalaryPer); // a period without an amount says nothing

        var j = VacancySources.Jobicy("""{"jobs":[{"id":1,"url":"https://jobicy.com/jobs/1","jobTitle":"R&amp;D Writer","companyName":"GitLab","jobIndustry":["Content &amp; Editorial"],"jobType":["Contract"],"jobGeo":"Israel,  Poland","jobDescription":"x","pubDate":"2026-12-26T06:22:08+00:00","salaryMin":100,"salaryMax":200,"salaryCurrency":"EUR","salaryPeriod":"yearly"}]}""")[0];
        Assert.Equal(("R&D Writer", ContractKind.Contractor, PayPeriod.Year), (j.Facts.Title, j.Facts.Contract, j.Facts.SalaryPer));
        Assert.True(VacancySources.TakesPeopleFrom("Israel", j));

        var ok = VacancySources.RemoteOk("""[{"legal":"terms"},{"position":"Dev","company":"C","url":"https://remoteok.com/1","tags":["c#"],"salary_min":0,"salary_max":0,"location":"US Only","date":"2026-12-25T02:40:23+00:00","description":"hasnâ\u0080\u0099t"}]""");
        Assert.Equal(("Dev", "hasn’t", null as decimal?), (Assert.Single(ok).Facts.Title, ok[0].Facts.Description, ok[0].Facts.SalaryFrom));

        var r = VacancySources.Remotive("""{"jobs":[{"url":"https://remotive.com/1","title":"Agent","company_name":"C","category":"Customer Service","tags":[],"job_type":"full_time","publication_date":"2026-12-18T17:17:18","candidate_required_location":"Worldwide","salary":"$20-30/h","description":"d"}]}""")[0];
        Assert.Equal(("Salary: $20-30/h\nd", null as decimal?, EmploymentKind.FullTime), (r.Facts.Description, r.Facts.SalaryFrom, r.Facts.Employment));

        var w = VacancySources.WeWorkRemotely("""<rss><channel><item><title>Lemon.io: React Developer</title><region>Anywhere in the World</region><skills>AWS, and Spring Boot</skills><category>Programming</category><type>Full-Time</type><pubDate>Tue, 22 Dec 2026 18:58:07 +0000</pubDate><guid>https://weworkremotely.com/remote-jobs/1</guid></item></channel></rss>""")[0];
        Assert.Equal(("React Developer", "Lemon.io", new DateOnly(2026, 12, 22)), (w.Facts.Title, w.Facts.Company, w.Facts.PostedOn));
        Assert.Equal(["AWS", "Spring Boot"], w.Facts.Skills);
    }

    [Fact]
    public void Where_the_hire_may_live_is_not_guessed()
    {
        Assert.True(From("Israel", "Job", "EMEA"));
        Assert.True(From("Israel", "Job"));
        Assert.False(From("Israel", "Job (US citizens only)"));
        Assert.Null(From("Israel", "Job", "Europe"));
        Assert.Null(From("Israel", "Job", "Remote"));
        Assert.Null(From("Israel", "Job", "Memphis"));
        Assert.Null(From("Israel", "Job", null));
        Assert.True(From("Georgia", "Job", "Georgia", "Poland"));
        Assert.Null(From("Georgia", "Job", "Poland"));
    }

    [Fact]
    public void Alert_emails_give_one_vacancy_for_each_link()
    {
        static List<FoundVacancy> Read(string from, string html) => VacancyMailParser.Parse(new MailItem(1, from, "Jobs", new DateTime(2026, 12, 26, 6, 0, 0, DateTimeKind.Utc), html, null));
        var all = Read("Agent@alljobs.co.il", """
            <a href="https://www.alljobs.co.il/">AllJobs</a>
            <a href="https://www.alljobs.co.il/Search/UploadSingle.aspx?JobID=111&amp;utm=1">נציג תמיכה בערב</a> חברה א, חיפה <a href="https://www.alljobs.co.il/Search/UploadSingle.aspx?JobID=111">לפרטים נוספים</a>
            <a href="https://click.alljobs.co.il/r?u=https%3A%2F%2Fwww.alljobs.co.il%2FSearch%2FUploadSingle.aspx%3FJobID%3D222">מתכנת</a> תל אביב
            """);
        Assert.Equal(["נציג תמיכה בערב", "מתכנת"], all.Select(v => v.Facts.Title));
        Assert.Equal("https://www.alljobs.co.il/Search/UploadSingle.aspx?JobID=222", all[1].Facts.Url);
        Assert.Contains("חיפה", all[0].Facts.Description);
        Assert.Equal((null as string, null as WorkFormat?), (all[0].Facts.Company, all[0].Facts.Format)); // in the text, but not marked: not guessed

        // As real emails come: AllJobs writes from alljob.co.il and leads through a redirect, JobMaster counts the clicks
        const string redirect = "http://www.alljobs.co.il/User/MailsRedirect/DailyMailRedirect.aspx?UserID=1&amp;Key=K&amp;P=";
        Assert.Equal(["333", "444"], Read("alljobs@alljob.co.il", $"""
            <a href="{redirect}/User/Agents?utm_id=x">כאן</a> <a href="{redirect}/Search/UploadSingle.aspx?JobID=333">מתכנת</a> <a href="{redirect}%2FSearch%2FUploadSingle.aspx%3FJobID%3D444%26x%3D1">מיישם</a>
            """).Select(v => v.Facts.Url!.Split('=')[1]));
        Assert.Equal("https://www.jobmaster.co.il/jobs/checknum.asp?key=9953774", Assert.Single(Read("a@jobmaster.co.il", """
            <a href="https://www.jobmaster.co.il/api/statsMailing/statsMailing-post.api.php?actionType=click&amp;count=1&amp;sourceLink=https%3A%2F%2Fwww.jobmaster.co.il%2Fjobs%2Fchecknum.asp%3Fkey%3D9953774%26ref%3Dmail">מתכנת</a>
            """)).Facts.Url);
        Assert.Contains("alljob.co.il", VacancyMailParser.Domains);

        // AllJobs: the vacancy is a row of a table, its link stands after it
        static string Row(string job, string company, string area, int id) => $"""<tr><td>{job} </td><td>{company}</td><td> {area} </td><td><a href="{redirect}/Search/UploadSingle.aspx&amp;JobID={id}_0_DeltaMail">לצפייה בפרטים</a></td></tr><tr><td><table><tr><td>'</td></tr></table></td></tr>""";
        var rows = Read("AllJobs@alljob.co.il", $"""
            <table><tr><td> תחום: שירות לקוחות איזור: עבודה מהבית</td></tr></table><table><tr><td> תפקיד </td><td> שם חברה </td><td> אזור </td><td></td></tr>
            {Row("עבודה מהבית כנציג /ת שירו...", "חברה א", "מספר אזורים", 501)}{Row("דרוש /ה נציג /ת...", "חברה ב", "<b>עבודה מהבית</b>", 502)}{Row("פקיד /ה", "", "חיפה", 503)}
            </table><table><tr><td> מציג 3 תוצאות <a href="{redirect}/SearchResultsGuest.aspx?page=1">לכל המשרות שמתאימות לך</a></td></tr></table>
            """).Select(v => v.Facts).ToList();
        Assert.Equal([("501", "עבודה מהבית כנציג /ת שירו...", "חברה א", null, null), ("502", "דרוש /ה נציג /ת...", "חברה ב", null, WorkFormat.Remote), ("503", "פקיד /ה", null, "חיפה", null as WorkFormat?)],
            rows.Select(f => (f.Url!.Split('=')[1], f.Title, f.Company, f.City, f.Format)));

        // JobMaster: one vacancy with its whole text, two buttons under it
        static string Counted(int key, string text) => $"""<a href="https://www.jobmaster.co.il/api/statsMailing/statsMailing-post.api.php?actionType=click&amp;sourceLink=https%3A%2F%2Fwww.jobmaster.co.il%2Fjobs%2Fchecknum.asp%3Fkey%3D{key}">{text}</a>""";
        var clerk = Assert.Single(Read("jobs@jobmaster.co.il", $"""
            <p>היי, מצאנו משרה חדשה</p><div><a href="https://www.jobmaster.co.il/code/kot/click.asp?i=1"> </a></div>
            <div><div>פקיד/ה</div> <div>&nbsp;</div> <div> נתניה, פארק תעשיות | משרה מלאה</div><p>תיאור המשרה: </p><p>לחברה גדולה דרוש/ה פקיד/ה.<br>שעות העבודה: 8:00 - 17:00</p></div>
            <div>{Counted(601, "צפיה בפרטים מלאים")}</div><p>במידה והכפתור אינו מגיב:<br>{Counted(601, "לחצו כאן - לצפייה בפרטים המלאים&nbsp;")}</p>
            """)).Facts;
        Assert.Equal(("פקיד/ה", "נתניה, פארק תעשיות", EmploymentKind.FullTime), (clerk.Title, clerk.City, clerk.Employment));
        Assert.EndsWith("שעות העבודה: 8:00 - 17:00", clerk.Description);
        Assert.DoesNotContain("מצאנו", clerk.Description);
        // The same email in another form: the job is in the subject, and the board's words under the buttons are not its text
        var other = Assert.Single(VacancyMailParser.Parse(new MailItem(1, "jobs@jobmaster.co.il", "דרוש/ה: נציג/ת שירות", DateTime.UtcNow, $"""
            <p>לחברה גדולה דרוש/ה נציג/ת</p><div>{Counted(602, "צפיה בפרטים מלאים")}</div><p>{Counted(602, "לחצו כאן - לצפייה בפרטים המלאים&nbsp;")} הפסק דיוורים נשלח אל: me@test.dev</p>
            """, null))).Facts;
        Assert.Equal(("נציג/ת שירות", "לחברה גדולה דרוש/ה נציג/ת"), (other.Title, other.Description));

        // GlatJobs puts a code of the person into the link
        Assert.Equal("https://www.glatjobs.co.il/Job/JobView?id=1332289", Assert.Single(Read("a@glatjobs.co.il", """<a href="http://www.glatjobs.co.il/Job/JobView?id=1332289&amp;Email=abc%3d%3d&amp;id=1332289">עבודה מהבית</a>""")).Facts.Url);

        Assert.Equal("https://www.linkedin.com/jobs/view/4012345678/", Read("jobalerts-noreply@linkedin.com", """<a href="https://www.linkedin.com/comm/jobs/view/4012345678/?trackingId=a">Support</a>""")[0].Facts.Url);
        Assert.Equal("https://il.indeed.com/viewjob?jk=0123456789abcdef", Read("alert@jobalerts.indeed.com", """<a href="https://il.indeed.com/rc/clk/dl?jk=0123456789abcdef&amp;from=ja">Clerk</a>""")[0].Facts.Url);
        Assert.Equal("https://www.drushim.co.il/job/36124545/7a8b/", Read("a@drushim.co.il", """<a href="https://www.drushim.co.il/job/36124545/7a8b/?x=1">Clerk</a>""")[0].Facts.Url);
        Assert.Empty(Read("someone@example.com", """<a href="https://www.linkedin.com/jobs/view/4012345678/">Support</a>"""));
        Assert.False(VacancyMailParser.IsBoard("x@notlinkedin.com"));
    }

    [Fact]
    public void The_schedule_runs_in_the_users_time_zone_and_makes_up_for_a_missed_time()
    {
        static DateTime Utc(int day, int hour) => new(2026, 12, day, hour, 0, 0, DateTimeKind.Utc);
        JobProfile P(DateTime? last, params DayOfWeek[] days) => new() { LastSearchAt = last, Search = new() { Auto = true, Times = ["08:00", "20:00"], Days = [.. days] } };
        // 08:00 in Israel is 06:00 UTC in winter; the 26th is a Saturday
        Assert.False(VacancySearch.IsDue(P(Utc(25, 19)), Utc(26, 5)));
        Assert.True(VacancySearch.IsDue(P(Utc(25, 19)), Utc(26, 6)));
        Assert.True(VacancySearch.IsDue(P(Utc(20, 19)), Utc(26, 5)));
        Assert.False(VacancySearch.IsDue(P(Utc(26, 7)), Utc(26, 17)));
        Assert.Equal(Utc(26, 18), VacancySearch.NextAt(P(Utc(26, 7)), Utc(26, 17)));
        Assert.False(VacancySearch.IsDue(P(Utc(24, 19), DayOfWeek.Sunday), Utc(26, 7)));
        Assert.Equal(Utc(27, 6), VacancySearch.NextAt(P(Utc(24, 19), DayOfWeek.Sunday), Utc(26, 7)));
        var off = P(null); off.Enabled = false;
        Assert.False(VacancySearch.IsDue(off, Utc(26, 7)));
        Assert.True(VacancySearch.IsDue(P(null), Utc(26, 7)));
        Assert.False(VacancySearch.IsDue(new JobProfile(), Utc(26, 7)));
    }
}

/// <summary>The whole search: sources, saving, reports, Telegram.</summary>
public class VacancySearchTests(CrmApp app) : IClassFixture<CrmApp>
{
    private static async Task<T> Read<T>(HttpResponseMessage res)
    {
        var text = await res.Content.ReadAsStringAsync();
        Assert.True(res.IsSuccessStatusCode, text);
        return JsonSerializer.Deserialize<T>(text, FactsJson.Options)!;
    }

    private async Task<T> With<T>(Func<VacancySearch, Task<T>> action)
    {
        using var scope = app.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<VacancySearch>());
    }

    private static string Remotive(params (int Id, string Title, string Where)[] jobs) => JsonSerializer.Serialize(new
    {
        jobs = jobs.Select(j => new { url = $"https://remotive.com/remote-jobs/{j.Id}", title = j.Title, company_name = $"Company {j.Id}", category = "Customer Service", job_type = "full_time", publication_date = DateTime.UtcNow.AddDays(-2).ToString("s"), candidate_required_location = j.Where, description = "Text" }),
    });

    [Fact]
    public async Task A_search_saves_the_best_new_vacancies_and_reports_every_source()
    {
        var client = await app.ClientFor(CrmApp.Admin);
        var other = await app.ClientFor(CrmApp.Manager);
        app.Boards.Answers["https://remotive.com/"] = Remotive((1, "Support Agent", "Worldwide"), (2, "Support Lead", "USA"), (3, "Support Clerk", "Europe"), (4, "Welder", "Worldwide"), (5, "Night Support", "Israel"));
        app.Boards.Answers["https://remoteok.com/"] = """[{"legal":"x"},{"position":"Support Agent","company":"Company 1","url":"https://remoteok.com/9","location":"Worldwide","date":"2026-12-24T00:00:00+00:00"}]""";
        app.Boards.Answers["https://weworkremotely.com/"] = "not xml";
        object Profile(int maxNew) => new
        {
            name = "Support", criteria = new { occupations = new[] { "support" }, rules = new { FromMyCountry = new { level = "Required" } } },
            search = new { saveAll = false, maxNew, sources = new[] { "Remotive", "Remote OK", "We Work Remotely", "Jobicy" } },
        };
        var profile = await Read<JobProfileDto>(await client.PostJson("/api/vacancies/profiles", Profile(2)));
        Assert.Equal((false, null as DateTime?), (profile.Search.Auto, profile.NextSearchAt));

        var run = await Read<JobSearchRunDto>(await client.PostJson($"/api/vacancies/profiles/{profile.Id}/search", new { }));
        // Support Agent is on two boards; the lead is for the USA only; a welder is not support; one of three is above the limit
        Assert.Equal((5, 2, 2, 1, 0), (run.Report.Checked, run.Report.NotFitting, run.Report.Added, run.Report.LeftOut, run.Report.AlreadySaved));
        Assert.Equal("answered in an unexpected form", run.Report.Sources.Single(s => s.Source == "We Work Remotely").Error);
        Assert.Equal("answered with error 503", run.Report.Sources.Single(s => s.Source == "Jobicy").Error);
        Assert.Equal(5, run.Report.Sources.Single(s => s.Source == "Remotive").Found);

        var asked = app.Boards.Asked.Count(u => u.StartsWith("https://remotive.com/"));
        await Read<JobProfileDto>(await client.PutJson($"/api/vacancies/profiles/{profile.Id}", Profile(10)));
        var again = await Read<JobSearchRunDto>(await client.PostJson($"/api/vacancies/profiles/{profile.Id}/search", new { }));
        Assert.Equal((1, 2), (again.Report.Added, again.Report.AlreadySaved));
        Assert.Equal(asked, app.Boards.Asked.Count(u => u.StartsWith("https://remotive.com/"))); // not asked twice in six hours

        var list = (await Read<List<VacancyDto>>(await client.GetAsync("/api/vacancies"))).Where(v => v.AddedBy == VacancySearch.Author).ToList();
        Assert.Equal([("Support Clerk", FitGroup.Clarify), ("Night Support", FitGroup.Fits), ("Support Agent", FitGroup.Fits)], list.Select(v => (v.Facts.Title, v.Fit!.Group)).OrderBy(x => x.Item2 == FitGroup.Fits).ThenBy(x => x.Title));
        Assert.Equal(2, (await Read<List<JobSearchRunDto>>(await client.GetAsync("/api/vacancies/searches"))).Count);

        // Nobody else's
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostJson($"/api/vacancies/profiles/{profile.Id}/search", new { })).StatusCode);
        Assert.Empty(await Read<List<JobSearchRunDto>>(await other.GetAsync("/api/vacancies/searches")));

        // A page that is gone closes the vacancy; one that opens stays
        await app.WithDb(async db =>
        {
            foreach (var v in await db.Vacancies.Where(v => v.AddedBy == VacancySearch.Author).ToListAsync()) v.Facts = v.Facts with { CheckedOn = new DateOnly(2026, 1, 1) };
        });
        app.Boards.Pages["https://remotive.com/remote-jobs/5"] = 404;
        app.Boards.Pages["https://remotive.com/remote-jobs/3"] = 403;
        Assert.Equal(1, await With(s => s.CloseGoneAsync(DateTime.UtcNow, default)));
        Assert.Equal("Night Support", (await Read<List<VacancyDto>>(await client.GetAsync("/api/vacancies"))).Single(v => v.Facts.Closed).Facts.Title);
    }

    [Fact]
    public async Task The_schedule_searches_the_emails_and_sends_one_message()
    {
        const long chat = 777001;
        var client = await app.ClientFor(CrmApp.Viewer);
        var userId = await app.UserId(CrmApp.Viewer);
        await app.WithDb(async db =>
        {
            (await db.Users.FindAsync(userId))!.TelegramChatId = chat;
            db.JobMailboxes.Add(new JobMailbox { UserId = userId, Address = "jobs@test.dev", PasswordCipher = app.Services.GetRequiredService<SecretBox>().Encrypt(app.Mailbox.Password) });
        });
        app.Mailbox.Emails.Add(new MailItem(1, "agent@alljobs.co.il", "s", DateTime.UtcNow.AddDays(-1), """<a href="https://www.alljobs.co.il/Search/UploadSingle.aspx?JobID=5">Evening &lt;clerk&gt;</a> Haifa""", null));
        // Saved, but above the level he applies for: no message about it
        app.Mailbox.Emails.Add(new MailItem(3, "agent@alljobs.co.il", "s", DateTime.UtcNow.AddDays(-1), """<a href="https://www.alljobs.co.il/Search/UploadSingle.aspx?JobID=7">Senior clerk</a> Haifa""", null));
        app.Mailbox.Emails.Add(new MailItem(2, "agent@alljobs.co.il", "old", DateTime.UtcNow.AddDays(-20), """<a href="https://www.alljobs.co.il/Search/UploadSingle.aspx?JobID=6">Old</a>""", null));
        var sources = await Read<VacancySourcesDto>(await client.GetAsync("/api/vacancies/sources"));
        Assert.True(sources is { MailConnected: true, TelegramLinked: true } && sources.Sources.Count == 7 && !sources.WebReady);

        var profile = await Read<JobProfileDto>(await client.PostJson("/api/vacancies/profiles", new
        {
            name = "Evening", criteria = new { levels = new[] { "Junior" }, chances = Array.Empty<string>(), free = new[] { new { days = new[] { "Monday" }, from = "17:00", to = "23:00" } }, rules = new { Schedule = new { level = "Required" } } },
            search = new { auto = true, sources = new[] { VacancySources.Mail } },
        }));
        Assert.NotNull(profile.NextSearchAt);
        Assert.Equal(1, await With(s => s.RunDueAsync(DateTime.UtcNow, default)));
        Assert.Equal(0, await With(s => s.RunDueAsync(DateTime.UtcNow, default)));

        var message = Assert.Single(app.Telegram.To(chat));
        Assert.Contains("Новые вакансии: 1", message);
        Assert.Contains("Evening &lt;clerk&gt;", message);
        Assert.Contains("❓ уточнить", message);
        Assert.Contains("Не указано: часы работы", message);
        Assert.Contains("JobID=5", message);
        var run = Assert.Single(await Read<List<JobSearchRunDto>>(await client.GetAsync("/api/vacancies/searches")));
        Assert.Equal((false, true, 2), (run.Manual, run.Report.Notified, run.Report.Added));

        // The next search starts where this one ended, and finds only what came since then
        app.Mailbox.Emails.Add(new MailItem(4, "agent@alljobs.co.il", "s", DateTime.UtcNow, """<a href="https://www.alljobs.co.il/Search/UploadSingle.aspx?JobID=8">Clerk</a> Haifa""", null));
        var next = await Read<JobSearchRunDto>(await client.PostJson($"/api/vacancies/profiles/{profile.Id}/search", new { }));
        Assert.Equal(("1 emails from job boards", 1), (Assert.Single(next.Report.Sources).Note, next.Report.Added));
        Assert.InRange(app.Mailbox.ReadSince[^2], DateTime.UtcNow.AddDays(-7).AddMinutes(-5), DateTime.UtcNow.AddDays(-7).AddMinutes(5));
        Assert.InRange(app.Mailbox.ReadSince[^1], DateTime.UtcNow.AddHours(-4), DateTime.UtcNow.AddHours(-2));

        // More than fit in one search: the newest are read, and the report says so
        await app.WithDb(async db => (await db.JobMailboxes.FindAsync(userId))!.UpdatedAt = DateTime.UtcNow.AddMinutes(1));
        for (var i = 0; i < 510; i++) app.Mailbox.Emails.Add(new MailItem(100 + i, "agent@alljobs.co.il", "s", DateTime.UtcNow, """<a href="https://www.alljobs.co.il/Search/UploadSingle.aspx?JobID=8">Clerk</a>""", null));
        Assert.Equal("the newest 500 of 513 emails from job boards", Assert.Single((await Read<JobSearchRunDto>(await client.PostJson($"/api/vacancies/profiles/{profile.Id}/search", new { }))).Report.Sources).Note);

        // A mailbox that refuses is said in the report, without the password
        app.Mailbox.Password = "changed";
        var failed = await Read<JobSearchRunDto>(await client.PostJson($"/api/vacancies/profiles/{profile.Id}/search", new { }));
        Assert.Contains("did not accept", Assert.Single(failed.Report.Sources).Error);

        foreach (var bad in new object[] { new { times = new[] { "8" } }, new { times = Array.Empty<string>() }, new { maxNew = 0 }, new { sources = new[] { "Somewhere" } } })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PutJson($"/api/vacancies/profiles/{profile.Id}", new { name = "Evening", search = bad })).StatusCode);
        // Settings that are not sent stay
        Assert.True((await Read<JobProfileDto>(await client.PutJson($"/api/vacancies/profiles/{profile.Id}", new { name = "Evening" }))).Search.Auto);
    }
}
