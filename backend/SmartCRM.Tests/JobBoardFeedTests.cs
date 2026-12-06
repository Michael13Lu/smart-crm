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
        Assert.Equal(("monthly", 10000m, 12500m, "EUR"), (b.BudgetType, b.BudgetMin, b.BudgetMax, b.Currency)); // a yearly salary per month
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
        Assert.StartsWith("Company: Delta. Company country: Spain. Location: Anywhere in the World.\nMigrate our Access tools", a.Description);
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

    [Theory]
    [InlineData("Pay: $60-80/hr, remote", "hourly", 60.0, 80, "USD")]
    [InlineData("Full-time (Contractor) | USD 3,000/month", "monthly", null, 3000, "USD")]
    [InlineData("Up to $100/hr", "hourly", null, 100, "USD")]
    [InlineData("€90k a year", "monthly", null, 7500, "EUR")]
    [InlineData("Salary: $120,000 - $150,000 per year", "monthly", 10000.0, 12500, "USD")]
    [InlineData("$50-75k/yr", "monthly", 4167.0, 6250, "USD")]
    [InlineData("Rate 45 GBP/hour", "hourly", null, 45, "GBP")]
    [InlineData("£500 per month stipend", "monthly", null, 500, "GBP")]
    public void Pay_is_read_from_the_text(string text, string type, double? min, double max, string currency)
    {
        var r = Rate.FromText(text);
        Assert.NotNull(r);
        Assert.Equal(type, r.Type);
        Assert.Equal(min is null ? (decimal?)null : Math.Round((decimal)min, 2), r.Min is null ? (decimal?)null : Math.Round(r.Min.Value, 2));
        Assert.Equal((decimal)max, r.Max);
        Assert.Equal(currency, r.Currency);
    }

    [Theory]
    [InlineData("We raised $5M in 2025 and have 40 engineers.")]
    [InlineData("Equity: 0.5% to 1%")]
    [InlineData("")]
    public void Text_without_a_pay_has_none(string text) => Assert.Null(Rate.FromText(text));

    [Fact]
    public void Hacker_news_pay_comes_from_the_post()
    {
        const string json = """
        {"hits":[{"objectID":"9","parent_id":1,"created_at_i":1796562014,
          "comment_text":"AI Sound Lab | Full Stack Lead (TS, Next.js) | REMOTE | Full-time (Contractor) | USD 3,000/month<p>Build it.</p>"}]}
        """;
        var a = Assert.Single(HackerNewsFeed.Parse(json, "1"));
        Assert.Equal(("monthly", 3000m, 3000m), (a.BudgetType, a.BudgetMax, a.BudgetUsd));
    }

    [Theory]
    [InlineData("C# Programming", new[] { "C# Programming", "C#" })]
    [InlineData("React.js", new[] { "React.js", "React" })]
    [InlineData("Next.js", new[] { "Next.js" })]
    [InlineData("Web Development", new[] { "Web Development" })]
    [InlineData("Software Development", new[] { "Software Development" })]
    [InlineData("Automation", new string[0])]
    public void Skills_have_their_plain_text_names(string skill, string[] names) =>
        Assert.Equal(names.OrderBy(n => n), LeadScorer.SkillNames(skill).OrderBy(n => n));

    [Fact]
    public void A_good_job_board_opening_can_reach_an_alert()
    {
        var c = LeadCriteria.From(new SmartCRM.Core.Entities.LeadSearchSettings());
        var ad = JobBoards.Opening("Hacker News", "1", "Acme | Full Stack Engineer | REMOTE | Contract",
            "We use C#, ASP.NET and React with PostgreSQL. Build dashboards for our CRM. $70/hr.", "https://news.ycombinator.com/item?id=1",
            [], Rate.FromText("$70/hr"), DateTime.UtcNow.AddHours(-1));
        var v = LeadScorer.Evaluate(ad, c, DateTime.UtcNow);
        Assert.True(v.Keep);
        Assert.Contains(v.Reasons, r => r.StartsWith("skills: ") && r.Contains("C# Programming") && r.Contains("React.js"));
        Assert.Contains("up to $70/h", v.Reasons);
        Assert.Contains("bids not shown", v.Reasons);
        Assert.True(v.Score >= 60, $"score {v.Score}: {string.Join("; ", v.Reasons)}");

        // Under the hourly minimum at full-time hours (15 × 160 = 2,400): dropped
        var cheap = ad with { BudgetType = "monthly", BudgetMin = null, BudgetMax = 1500 };
        Assert.False(LeadScorer.Evaluate(cheap, c, DateTime.UtcNow).Keep);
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
