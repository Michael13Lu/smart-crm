using SmartCRM.API.Services;

namespace SmartCRM.Tests;

/// <summary>The job board feeds read the platforms' own response shapes (trimmed samples of real responses).</summary>
public class JobBoardFeedTests
{
    [Fact]
    public void Himalayas_contractor_jobs_are_read()
    {
        const string json = """
        {"totalCount":2,"jobs":[
          {"title":"Full-Stack Developer (Python, React)","companyName":"Acme","employmentType":"Contractor",
           "minSalary":"60","maxSalary":"90","salaryPeriod":"hourly","currency":"USD",
           "locationRestrictions":["Germany","Poland"],"categories":["Full-Stack-Developer","React"],
           "description":"<p>Build our <b>CRM</b> &amp; API.</p><ul><li>React</li></ul>","pubDate":1796562014,
           "applicationLink":"https://himalayas.app/companies/acme/jobs/full-stack-developer?utm=x",
           "guid":"https://himalayas.app/companies/acme/jobs/full-stack-developer"},
          {"title":"Go Engineer","companyName":"Beta","minSalary":"120000","maxSalary":"150000","salaryPeriod":"yearly",
           "currency":"EUR","locationRestrictions":[],"categories":[],"description":"Go","pubDate":"1796562000",
           "applicationLink":"https://himalayas.app/companies/beta/jobs/go","guid":"https://himalayas.app/companies/beta/jobs/go"}
        ]}
        """;
        var list = HimalayasFeed.Parse(json);
        Assert.Equal(2, list.Count);

        var a = list[0];
        Assert.Equal("Himalayas", a.Source);
        Assert.Equal("acme/jobs/full-stack-developer", a.ExternalId);
        Assert.Equal("https://himalayas.app/companies/acme/jobs/full-stack-developer?utm=x", a.Url); // the apply link, unchanged
        Assert.StartsWith("Company: Acme. Location: Germany, Poland.\nBuild our CRM & API.", a.Description);
        Assert.Contains("• React", a.Description);
        Assert.Equal(["Full Stack Developer", "React"], a.Skills);
        Assert.Equal(("hourly", 60m, 90m, 90m), (a.BudgetType, a.BudgetMin, a.BudgetMax, a.BudgetUsd));
        Assert.Null(a.BidCount);
        Assert.True(a.IsJobAd);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1796562014).UtcDateTime, a.PostedAt);

        var b = list[1];
        Assert.Contains("Location: Worldwide", b.Description);
        Assert.Equal(("fixed", (decimal?)null, (decimal?)null), (b.BudgetType, b.BudgetMin, b.BudgetMax)); // a yearly salary is no budget
    }

    [Fact]
    public void Jobicy_takes_contract_and_freelance_jobs_only()
    {
        const string json = """
        {"jobs":[
          {"id":"1","url":"https://jobicy.com/jobs/1-react","jobTitle":"Freelance React &amp; Node Developer","companyName":"Gamma",
           "jobIndustry":["Software Engineering"],"jobType":["Contract"],"jobGeo":"Europe","jobDescription":"<p>Dashboards</p>",
           "pubDate":"2026-12-06T15:01:56+00:00","salaryMin":"40","salaryMax":"55","salaryCurrency":"USD","salaryPeriod":"hourly"},
          {"id":"2","url":"https://jobicy.com/jobs/2","jobTitle":"Backend Engineer","jobType":["Full-Time"],
           "pubDate":"2026-12-06T15:01:56+00:00"}
        ]}
        """;
        var a = Assert.Single(JobicyFeed.Parse(json));
        Assert.Equal(("Jobicy", "1", "Freelance React & Node Developer"), (a.Source, a.ExternalId, a.Title));
        Assert.StartsWith("Company: Gamma. Location: Europe.\nDashboards", a.Description);
        Assert.Equal(("hourly", 55m), (a.BudgetType, a.BudgetMax));
        Assert.Equal(new DateTime(2026, 12, 6, 15, 1, 56, DateTimeKind.Utc), a.PostedAt);
        Assert.True(a.IsJobAd);
    }

    [Fact]
    public void We_work_remotely_takes_contract_jobs_only()
    {
        const string xml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <rss version="2.0"><channel>
          <item><title>Delta: Senior .NET Developer</title><region>Anywhere in the World</region><country>Spain</country>
            <skills>C#, Azure</skills><category>Back-End Programming</category><type>Contract</type>
            <description>&lt;p&gt;Migrate our &lt;strong&gt;Access&lt;/strong&gt; tools&lt;/p&gt;</description>
            <pubDate>Sat, 05 Dec 2026 18:31:39 +0000</pubDate>
            <guid>https://weworkremotely.com/remote-jobs/delta-senior-net-developer</guid>
            <link>https://weworkremotely.com/remote-jobs/delta-senior-net-developer?utm_source=rss</link></item>
          <item><title>Echo: Payments Engineer</title><type>Full-Time</type>
            <pubDate>Sat, 05 Dec 2026 18:31:39 +0000</pubDate><guid>https://weworkremotely.com/remote-jobs/echo</guid></item>
        </channel></rss>
        """;
        var a = Assert.Single(WeWorkRemotelyFeed.Parse(xml));
        Assert.Equal(("We Work Remotely", "delta-senior-net-developer", "Senior .NET Developer"), (a.Source, a.ExternalId, a.Title));
        Assert.Equal("https://weworkremotely.com/remote-jobs/delta-senior-net-developer", a.Url);
        Assert.StartsWith("Company: Delta. Location: Anywhere in the World, Spain.\nMigrate our Access tools", a.Description);
        Assert.Equal(["C#", "Azure", "Back-End Programming"], a.Skills);
        Assert.Equal(new DateTime(2026, 12, 5, 18, 31, 39, DateTimeKind.Utc), a.PostedAt);
    }

    [Fact]
    public void Hacker_news_takes_remote_contract_posts_of_the_hiring_thread()
    {
        const string json = """
        {"hits":[
          {"objectID":"101","parent_id":500,"created_at_i":1796562014,
           "comment_text":"Acme | Full Stack Engineer (React, Postgres) | REMOTE (EU) | Contract<p>We build dashboards.</p>"},
          {"objectID":"102","parent_id":500,"created_at_i":1796562014,
           "comment_text":"Beta | Backend Engineer | REMOTE | Full-time<p>Go and Kafka.</p>"},
          {"objectID":"103","parent_id":500,"created_at_i":1796562014,
           "comment_text":"Gamma | Contractor wanted | Onsite in Berlin"},
          {"objectID":"104","parent_id":101,"created_at_i":1796562014,
           "comment_text":"Is this remote contract role open to the US?"}
        ]}
        """;
        var a = Assert.Single(HackerNewsFeed.Parse(json, "500"));
        Assert.Equal(("Hacker News", "101"), (a.Source, a.ExternalId));
        Assert.Equal("Acme | Full Stack Engineer (React, Postgres) | REMOTE (EU) | Contract", a.Title);
        Assert.Equal("https://news.ycombinator.com/item?id=101", a.Url);
        Assert.Contains("We build dashboards.", a.Description);
        Assert.True(a.IsJobAd);
    }

    [Fact]
    public void Long_platform_ids_fit_the_column()
    {
        var id = JobBoards.Id(new string('x', 300));
        Assert.Equal(40, id.Length);
        Assert.Equal(id, JobBoards.Id(new string('x', 300)));
        Assert.Equal("short", JobBoards.Id("short"));
    }
}
