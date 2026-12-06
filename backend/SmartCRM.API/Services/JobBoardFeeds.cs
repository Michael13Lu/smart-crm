using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace SmartCRM.API.Services;

/// <summary>
/// Remote job boards with free public feeds. They list contract and freelance openings at companies
/// (not one-off projects) and do not show how many people applied. Only contract and freelance
/// openings are taken; full-time jobs are left out. Every listing links to the original page,
/// as the boards' terms ask, and the platform name is shown as the source.
/// </summary>
public static class JobBoards
{
    /// <summary>Plain text from a feed's HTML: tags out, entities decoded, paragraphs kept as line breaks.</summary>
    public static string Text(string? html)
    {
        if (string.IsNullOrEmpty(html)) return "";
        // Hacker News separates paragraphs with a bare <p>
        var t = Regex.Replace(html, @"<\s*(br|p|/p|/li|/h\d|div|/div)\b[^>]*>", "\n", RegexOptions.IgnoreCase);
        t = Regex.Replace(t, @"<\s*li[^>]*>", "• ", RegexOptions.IgnoreCase);
        t = Regex.Replace(t, "<[^>]+>", " ");
        t = WebUtility.HtmlDecode(t);
        t = Regex.Replace(t, @"[ \t ]+", " ");
        t = Regex.Replace(t, @" ?\n[ \n]*", "\n");
        return t.Trim();
    }

    /// <summary>A board's region field ("UK,  USA", "USA Only", "Anywhere in the World") as a list; null when empty.</summary>
    public static IReadOnlyList<string>? Regions(string? field)
    {
        var list = (field ?? "").Split([',', ';', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(r => Regex.Replace(r, @"\s+only$", "", RegexOptions.IgnoreCase).Trim()).Where(r => r.Length > 0).ToList();
        return list.Count > 0 ? list : null;
    }

    /// <summary>The platform's id, or a hash of it when it is longer than the column allows.</summary>
    public static string Id(string value) => value.Length <= 100
        ? value
        : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))[..40].ToLowerInvariant();

    /// <summary>Company and where the worker can be, first in the text.</summary>
    public static string Describe(string? company, string? location, string body, string? companyCountry = null)
    {
        var head = new List<string>();
        if (!string.IsNullOrWhiteSpace(company)) head.Add($"Company: {company.Trim()}");
        if (!string.IsNullOrWhiteSpace(companyCountry)) head.Add($"Company country: {companyCountry.Trim()}");
        if (!string.IsNullOrWhiteSpace(location)) head.Add($"Location: {location.Trim()}");
        return head.Count == 0 ? body : string.Join(". ", head) + ".\n" + body;
    }

    /// <summary>
    /// The pay of an opening: hourly or monthly (a yearly salary is shown per month).
    /// From the feed's own fields when it has them, otherwise from the text ("$60–80/hr", "USD 3,000/month", "€90k a year").
    /// </summary>
    public static Rate? Pay(string? period, decimal? min, decimal? max, string? currency, string text) =>
        Rate.Of(period, min, max, currency) ?? Rate.FromText(text);

    /// <summary>
    /// Rough rates for comparing a pay with the minimums; the pay itself is shown in its own currency.
    /// Freelancer.com gives its own rate, job boards do not.
    /// </summary>
    public static decimal? UsdRate(string currency) => currency.ToUpperInvariant() switch
    {
        "USD" => 1m,
        "EUR" => 1.08m,
        "GBP" => 1.27m,
        _ => null,
    };

    /// <summary>A job board opening: no bid count, pay if found.</summary>
    public static FeedProject Opening(string source, string id, string title, string description, string url,
        IReadOnlyList<string> skills, Rate? pay, DateTime postedAt, IReadOnlyList<string>? regions = null) =>
        new(source, id, title, description, url, skills,
            pay?.Type ?? "fixed", pay?.Min, pay?.Max, pay?.Currency ?? "USD", UsdRate(pay?.Currency ?? "USD"),
            null, null, postedAt, IsJobAd: true, WorkerRegions: regions);

    public static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v)
            ? v.ValueKind switch
            {
                JsonValueKind.String => v.GetString(),
                JsonValueKind.Number => v.GetRawText(),
                _ => null,
            }
            : null;

    public static decimal? Dec(JsonElement e, string name) =>
        decimal.TryParse(Str(e, name), NumberStyles.Number, CultureInfo.InvariantCulture, out var d) && d > 0 ? d : null;

    public static IReadOnlyList<string> Strings(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v)
            ? v.ValueKind switch
            {
                JsonValueKind.Array => v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String)
                    .Select(x => x.GetString()!).ToList(),
                JsonValueKind.String => [v.GetString()!],
                _ => [],
            }
            : [];
}

/// <summary>Pay of a job board opening: "hourly" or "monthly", in the opening's currency.</summary>
public sealed record Rate(string Type, decimal? Min, decimal? Max, string Currency)
{
    private const string Cur = @"(?<cur>US\$|\$|USD|€|EUR|£|GBP)";
    private const string Num = @"(?<{0}>\d{{1,3}}(?:[,.]\d{{3}})+|\d+(?:\.\d+)?)\s?(?<{0}k>[kK])?";
    private const string Per = @"\s?(?:/|per|an|a)\s?(?<per>hour|hr|h|month|mo|year|yr|annum)\b";
    private static readonly Regex Before = new(Cur + @"\s?" + string.Format(Num, "a")
        + @"(?:\s?(?:-|–|to)\s?(?:US\$|\$|USD|€|EUR|£|GBP)?\s?" + string.Format(Num, "b") + ")?" + Per,
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex After = new(string.Format(Num, "a") + @"(?:\s?(?:-|–|to)\s?" + string.Format(Num, "b") + @")?\s?"
        + Cur + Per, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>From a feed's fields; null when the period or the amount is missing.</summary>
    public static Rate? Of(string? period, decimal? min, decimal? max, string? currency)
    {
        if (min is null && max is null) return null;
        var cur = (currency ?? "USD").Trim().ToUpperInvariant();
        return period?.Trim().ToLowerInvariant() switch
        {
            "hourly" or "hour" or "hr" or "h" => new("hourly", min, max, cur),
            "monthly" or "month" or "mo" => new("monthly", min, max, cur),
            "yearly" or "annual" or "annually" or "year" or "yr" or "annum" => new("monthly", PerMonth(min), PerMonth(max), cur),
            _ => null,
        };
    }

    private static decimal? PerMonth(decimal? year) => year is { } y ? Math.Round(y / 12) : null;

    /// <summary>The first amount with a period in the text, e.g. "$60–80/hr", "USD 3,000/month", "€90k a year".</summary>
    public static Rate? FromText(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var m = Before.Match(text);
        if (!m.Success) m = After.Match(text);
        if (!m.Success) return null;
        var a = Amount(m, "a"); var b = Amount(m, "b");
        if (a is null) return null;
        var cur = m.Groups["cur"].Value.ToUpperInvariant() switch
        {
            "€" or "EUR" => "EUR",
            "£" or "GBP" => "GBP",
            _ => "USD",
        };
        var period = m.Groups["per"].Value.ToLowerInvariant() switch
        {
            "hour" or "hr" or "h" => "hourly",
            "month" or "mo" => "monthly",
            _ => "yearly",
        };
        // "$50-75k" means both are thousands
        if (b is not null && m.Groups["bk"].Success && !m.Groups["ak"].Success && a < 1000) a *= 1000;
        return Of(period, b is null ? null : a, b ?? a, cur);
    }

    private static decimal? Amount(Match m, string group)
    {
        var g = m.Groups[group];
        if (!g.Success) return null;
        var digits = Regex.Replace(g.Value, @"[,.](?=\d{3}\b)", "");
        if (!decimal.TryParse(digits, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) || d <= 0) return null;
        return m.Groups[group + "k"].Success ? d * 1000 : d;
    }
}

/// <summary>Himalayas (himalayas.app): remote contractor openings for developers, newest first. No key needed.</summary>
public sealed class HimalayasFeed(HttpClient http, ILogger<HimalayasFeed> log) : IJobFeed
{
    private static readonly string[] Queries = ["developer", "engineer"];

    public string Source => "Himalayas";
    public TimeSpan Every => TimeSpan.FromHours(1);

    public async Task<IReadOnlyList<FeedProject>> FetchAsync(IReadOnlyList<string> skills, CancellationToken ct = default)
    {
        var list = new Dictionary<string, FeedProject>();
        foreach (var q in Queries)
        {
            var json = await http.GetStringAsync(
                $"https://himalayas.app/jobs/api/search?employment_type=Contractor&sort=recent&limit=20&q={q}", ct);
            foreach (var p in Parse(json, log)) list.TryAdd(p.ExternalId, p);
        }
        return list.Values.ToList();
    }

    public static List<FeedProject> Parse(string json, ILogger? log = null)
    {
        using var doc = JsonDocument.Parse(json);
        var list = new List<FeedProject>();
        if (!doc.RootElement.TryGetProperty("jobs", out var jobs) || jobs.ValueKind != JsonValueKind.Array) return list;
        foreach (var j in jobs.EnumerateArray())
        {
            try
            {
                var url = JobBoards.Str(j, "applicationLink") ?? JobBoards.Str(j, "guid") ?? "";
                var id = (JobBoards.Str(j, "guid") ?? url).Replace("https://himalayas.app/companies/", "");
                if (url.Length == 0 || !long.TryParse(JobBoards.Str(j, "pubDate"), out var posted)) continue;
                var body = JobBoards.Text(JobBoards.Str(j, "description"));
                var pay = JobBoards.Pay(JobBoards.Str(j, "salaryPeriod"), JobBoards.Dec(j, "minSalary"), JobBoards.Dec(j, "maxSalary"),
                    JobBoards.Str(j, "currency"), body);
                // Where the hire can live; an empty list means anywhere
                var regions = JobBoards.Strings(j, "locationRestrictions");
                list.Add(JobBoards.Opening(
                    "Himalayas", JobBoards.Id(id), JobBoards.Str(j, "title")?.Trim() ?? "",
                    JobBoards.Describe(JobBoards.Str(j, "companyName"),
                        regions.Count > 0 ? string.Join(", ", regions) : "Worldwide", body),
                    url,
                    JobBoards.Strings(j, "categories").Select(c => c.Replace('-', ' ')).ToList(),
                    pay,
                    DateTimeOffset.FromUnixTimeSeconds(posted).UtcDateTime,
                    regions.Count > 0 ? regions : null));
            }
            catch (Exception ex) when (ex is InvalidOperationException or FormatException or KeyNotFoundException)
            {
                log?.LogDebug("Skipped a Himalayas job: {Error}", ex.GetType().Name);
            }
        }
        return list;
    }
}

/// <summary>Jobicy (jobicy.com): remote openings in software engineering; contract and freelance ones are taken.</summary>
public sealed class JobicyFeed(HttpClient http, ILogger<JobicyFeed> log) : IJobFeed
{
    public string Source => "Jobicy";
    public TimeSpan Every => TimeSpan.FromHours(1);

    public async Task<IReadOnlyList<FeedProject>> FetchAsync(IReadOnlyList<string> skills, CancellationToken ct = default) =>
        Parse(await http.GetStringAsync("https://jobicy.com/api/jobs?count=100&industry=dev", ct), log);

    public static List<FeedProject> Parse(string json, ILogger? log = null)
    {
        using var doc = JsonDocument.Parse(json);
        var list = new List<FeedProject>();
        if (!doc.RootElement.TryGetProperty("jobs", out var jobs) || jobs.ValueKind != JsonValueKind.Array) return list;
        foreach (var j in jobs.EnumerateArray())
        {
            try
            {
                var kinds = JobBoards.Strings(j, "jobType");
                if (!kinds.Any(k => k.Contains("contract", StringComparison.OrdinalIgnoreCase)
                                    || k.Contains("freelance", StringComparison.OrdinalIgnoreCase))) continue;
                var url = JobBoards.Str(j, "url");
                if (string.IsNullOrEmpty(url) || JobBoards.Str(j, "id") is not { } id
                    || !DateTimeOffset.TryParse(JobBoards.Str(j, "pubDate"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var posted))
                    continue;
                var body = JobBoards.Text(JobBoards.Str(j, "jobDescription"));
                var pay = JobBoards.Pay(JobBoards.Str(j, "salaryPeriod"), JobBoards.Dec(j, "salaryMin"), JobBoards.Dec(j, "salaryMax"),
                    JobBoards.Str(j, "salaryCurrency"), body);
                list.Add(JobBoards.Opening(
                    "Jobicy", JobBoards.Id(id), WebUtility.HtmlDecode(JobBoards.Str(j, "jobTitle") ?? "").Trim(),
                    JobBoards.Describe(JobBoards.Str(j, "companyName"), JobBoards.Str(j, "jobGeo"), body),
                    url, JobBoards.Strings(j, "jobIndustry").Select(WebUtility.HtmlDecode).OfType<string>().ToList(),
                    pay, posted.UtcDateTime, JobBoards.Regions(JobBoards.Str(j, "jobGeo"))));
            }
            catch (Exception ex) when (ex is InvalidOperationException or FormatException)
            {
                log?.LogDebug("Skipped a Jobicy job: {Error}", ex.GetType().Name);
            }
        }
        return list;
    }
}

/// <summary>We Work Remotely: the programming categories' RSS feeds; contract openings are taken.</summary>
public sealed class WeWorkRemotelyFeed(HttpClient http, ILogger<WeWorkRemotelyFeed> log) : IJobFeed
{
    private static readonly string[] Categories =
        ["remote-back-end-programming-jobs", "remote-front-end-programming-jobs", "remote-full-stack-programming-jobs"];

    public string Source => "We Work Remotely";
    /// <summary>The full-stack feed alone is several megabytes: asked every two hours.</summary>
    public TimeSpan Every => TimeSpan.FromHours(2);

    public async Task<IReadOnlyList<FeedProject>> FetchAsync(IReadOnlyList<string> skills, CancellationToken ct = default)
    {
        var list = new Dictionary<string, FeedProject>();
        foreach (var c in Categories)
            foreach (var p in Parse(await http.GetStringAsync($"https://weworkremotely.com/categories/{c}.rss", ct), log))
                list.TryAdd(p.ExternalId, p);
        return list.Values.ToList();
    }

    public static List<FeedProject> Parse(string xml, ILogger? log = null)
    {
        var list = new List<FeedProject>();
        foreach (var item in XDocument.Parse(xml).Descendants("item"))
        {
            string? V(string name) => item.Element(name)?.Value.Trim();
            if (!(V("type") ?? "").Contains("contract", StringComparison.OrdinalIgnoreCase)) continue;
            var guid = V("guid") ?? V("link");
            if (string.IsNullOrEmpty(guid)
                || !DateTimeOffset.TryParse(V("pubDate"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var posted))
            {
                log?.LogDebug("Skipped a We Work Remotely job without a link or date");
                continue;
            }
            // "Company: Role" is the feed's title
            var title = V("title") ?? "";
            var colon = title.IndexOf(": ", StringComparison.Ordinal);
            var (company, role) = colon > 0 ? (title[..colon], title[(colon + 2)..]) : (null, title);
            // <region> is where the hire can be; <country> is where the company is
            var body = JobBoards.Text(V("description"));
            list.Add(JobBoards.Opening(
                "We Work Remotely", JobBoards.Id(guid.Replace("https://weworkremotely.com/remote-jobs/", "")), role.Trim(),
                JobBoards.Describe(company, V("region"), body, Flagless(V("country"))),
                guid, (V("skills") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Append(V("category") ?? "").Where(s => s.Length > 0).ToList(),
                Rate.FromText(body), posted.UtcDateTime, JobBoards.Regions(V("region"))));
        }
        return list;
    }

    /// <summary>"🇲🇽 Mexico" → "Mexico".</summary>
    private static string? Flagless(string? country) =>
        country is null ? null : Regex.Replace(country, @"[\uD83C][\uDDE6-\uDDFF]", "").Trim();
}

/// <summary>
/// Hacker News "Ask HN: Who is hiring?" (monthly thread, read through the free Algolia HN API):
/// top-level posts that offer contract or freelance work and mention remote.
/// </summary>
public sealed class HackerNewsFeed(HttpClient http) : IJobFeed
{
    private const string Api = "https://hn.algolia.com/api/v1";
    private static readonly Regex Contract = new(@"\b(contract|contractor|contracting|freelance|freelancer|part[- ]time contract)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Remote = new(@"\bremote\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public string Source => "Hacker News";
    public TimeSpan Every => TimeSpan.FromHours(3);

    public async Task<IReadOnlyList<FeedProject>> FetchAsync(IReadOnlyList<string> skills, CancellationToken ct = default)
    {
        using var stories = JsonDocument.Parse(await http.GetStringAsync($"{Api}/search_by_date?tags=story,author_whoishiring&hitsPerPage=5", ct));
        var thread = stories.RootElement.GetProperty("hits").EnumerateArray()
            .FirstOrDefault(h => (JobBoards.Str(h, "title") ?? "").StartsWith("Ask HN: Who is hiring?", StringComparison.OrdinalIgnoreCase));
        if (JobBoards.Str(thread, "objectID") is not { } storyId) return [];
        return Parse(await http.GetStringAsync($"{Api}/search_by_date?tags=comment,story_{storyId}&hitsPerPage=1000", ct), storyId);
    }

    public static List<FeedProject> Parse(string json, string storyId)
    {
        using var doc = JsonDocument.Parse(json);
        var list = new List<FeedProject>();
        foreach (var c in doc.RootElement.GetProperty("hits").EnumerateArray())
        {
            if (JobBoards.Str(c, "parent_id") != storyId) continue; // replies to posts are not posts
            var text = JobBoards.Text(JobBoards.Str(c, "comment_text"));
            if (!Contract.IsMatch(text) || !Remote.IsMatch(text)) continue;
            if (JobBoards.Str(c, "objectID") is not { } id || !long.TryParse(JobBoards.Str(c, "created_at_i"), out var posted)) continue;
            // The first line is the post's header: "Company | Role | Location | Terms"
            var first = text.Split('\n', 2)[0].Trim();
            var title = first.Length <= 200 ? first : first[..199] + "…";
            list.Add(JobBoards.Opening(
                "Hacker News", id, title, text, $"https://news.ycombinator.com/item?id={id}", [],
                Rate.FromText(text), DateTimeOffset.FromUnixTimeSeconds(posted).UtcDateTime));
        }
        return list;
    }
}
