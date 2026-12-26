using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using SmartCRM.Core.Entities;

namespace SmartCRM.API.Services;

/// <summary>A vacancy as a source gives it. <paramref name="Regions"/>: where the hire may live; empty = anywhere, null = the source does not say.</summary>
public sealed record FoundVacancy(VacancyFacts Facts, IReadOnlyList<string>? Regions);

/// <summary>
/// A job board that lets programs read it. Only what a board states is taken; the link always opens the board's own page
/// and the board is named, as their terms ask.
/// </summary>
/// <param name="Every">The same address is not asked more often than this.</param>
public sealed record VacancySource(string Name, string About, string Host, TimeSpan Every, Func<JobCriteria, IEnumerable<string>> Urls, Func<string, List<FoundVacancy>> Parse);

public static class VacancySources
{
    /// <summary>The name of the user's own mailbox among the sources.</summary>
    public const string Mail = "Job alert emails";
    /// <summary>The web search among the sources; its vacancies carry the name of the site they are on.</summary>
    public const string Web = "Web search";

    public static readonly IReadOnlyList<VacancySource> All =
    [
        new("Himalayas", "Remote jobs in every profession, searched by your professions and country", "himalayas.app", TimeSpan.FromHours(1), HimalayasUrls, Himalayas),
        new("Jobicy", "Remote jobs of the last seven days", "jobicy.com", TimeSpan.FromHours(1),
            c => c.Country.Length == 0 ? [JobicyApi] : [JobicyApi, $"{JobicyApi}&geo={Uri.EscapeDataString(c.Country.ToLowerInvariant().Replace(' ', '-'))}"], Jobicy),
        // Their terms: no more than four times a day
        new("Remotive", "Remote jobs, a small hand-picked list", "remotive.com", TimeSpan.FromHours(6), _ => ["https://remotive.com/api/remote-jobs"], Remotive),
        new("Remote OK", "Remote jobs, mostly in technology", "remoteok.com", TimeSpan.FromHours(3), _ => ["https://remoteok.com/api"], RemoteOk),
        new("We Work Remotely", "Remote jobs: technology, support, sales, marketing", "weworkremotely.com", TimeSpan.FromHours(2), _ => ["https://weworkremotely.com/remote-jobs.rss"], WeWorkRemotely),
    ];

    private const string JobicyApi = "https://jobicy.com/api/jobs?count=100";

    /// <summary>One search per profession (the board is in English); without one, the newest that take people from the user's country.</summary>
    private static IEnumerable<string> HimalayasUrls(JobCriteria c)
    {
        var url = "https://himalayas.app/jobs/api/search?sort=recent" + (c.Country.Length > 0 ? "&country=" + Uri.EscapeDataString(c.Country) : "");
        var words = c.Occupations.Concat(c.Occupations.Count == 0 ? c.Skills : []).Where(w => w.All(char.IsAscii)).Take(5).ToList();
        if (words.Count > 0) return words.Select(w => $"{url}&q={Uri.EscapeDataString(w)}");
        if (c.Employment is [EmploymentKind.PartTime]) url += "&employment_type=Part%20Time";
        return Enumerable.Range(1, 3).Select(page => $"{url}&page={page}");
    }

    // ── What each board answers ───────────────────────────────────

    public static List<FoundVacancy> Himalayas(string json) => Jobs(json, j => new FoundVacancy(new VacancyFacts
    {
        Title = JobBoards.Str(j, "title") ?? "", Company = JobBoards.Str(j, "companyName"), Source = "Himalayas", Format = WorkFormat.Remote,
        Url = JobBoards.Str(j, "applicationLink") ?? JobBoards.Str(j, "guid"), Description = JobBoards.Text(JobBoards.Str(j, "description")),
        Occupation = string.Join(", ", JobBoards.Strings(j, "categories").Select(c => c.Replace('-', ' '))),
        Employment = Employment([JobBoards.Str(j, "employmentType")]), Contract = Contract([JobBoards.Str(j, "employmentType")]),
        PostedOn = long.TryParse(JobBoards.Str(j, "pubDate"), out var at) ? DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeSeconds(at).UtcDateTime) : null,
    }.WithPay(JobBoards.Dec(j, "minSalary"), JobBoards.Dec(j, "maxSalary"), JobBoards.Str(j, "currency"), JobBoards.Str(j, "salaryPeriod")),
        j.TryGetProperty("locationRestrictions", out var where) && where.ValueKind == JsonValueKind.Array ? JobBoards.Strings(j, "locationRestrictions") : null));

    public static List<FoundVacancy> Jobicy(string json) => Jobs(json, j => new FoundVacancy(new VacancyFacts
    {
        Title = WebUtility.HtmlDecode(JobBoards.Str(j, "jobTitle")) ?? "", Company = WebUtility.HtmlDecode(JobBoards.Str(j, "companyName")), Source = "Jobicy", Format = WorkFormat.Remote,
        Url = JobBoards.Str(j, "url"), Description = JobBoards.Text(JobBoards.Str(j, "jobDescription")),
        Occupation = string.Join(", ", JobBoards.Strings(j, "jobIndustry").Select(WebUtility.HtmlDecode)),
        Employment = Employment(JobBoards.Strings(j, "jobType")), Contract = Contract(JobBoards.Strings(j, "jobType")), PostedOn = Day(JobBoards.Str(j, "pubDate")),
    }.WithPay(JobBoards.Dec(j, "salaryMin"), JobBoards.Dec(j, "salaryMax"), JobBoards.Str(j, "salaryCurrency"), JobBoards.Str(j, "salaryPeriod")), JobBoards.Regions(JobBoards.Str(j, "jobGeo"))));

    public static List<FoundVacancy> Remotive(string json) => Jobs(json, j =>
    {
        // The pay is free text there: shown as written, never turned into a number
        var pay = JobBoards.Str(j, "salary");
        return new FoundVacancy(new VacancyFacts
        {
            Title = JobBoards.Str(j, "title") ?? "", Company = JobBoards.Str(j, "company_name"), Source = "Remotive", Format = WorkFormat.Remote, Url = JobBoards.Str(j, "url"),
            Description = (string.IsNullOrWhiteSpace(pay) ? "" : $"Salary: {pay}\n") + JobBoards.Text(JobBoards.Str(j, "description")), Occupation = JobBoards.Str(j, "category"),
            Skills = Tags(JobBoards.Strings(j, "tags")), Employment = Employment([JobBoards.Str(j, "job_type")]), Contract = Contract([JobBoards.Str(j, "job_type")]),
            PostedOn = Day(JobBoards.Str(j, "publication_date")),
        }, JobBoards.Regions(JobBoards.Str(j, "candidate_required_location")));
    });

    /// <summary>A plain list whose first item is the terms of use.</summary>
    public static List<FoundVacancy> RemoteOk(string json) => Jobs(json, j => JobBoards.Str(j, "position") is not { } title ? null : new FoundVacancy(new VacancyFacts
    {
        Title = Repaired(WebUtility.HtmlDecode(title)), Company = Repaired(WebUtility.HtmlDecode(JobBoards.Str(j, "company") ?? "")), Source = "Remote OK", Format = WorkFormat.Remote,
        Url = JobBoards.Str(j, "url"), Description = JobBoards.Text(Repaired(JobBoards.Str(j, "description") ?? "")), Skills = Tags(JobBoards.Strings(j, "tags")), PostedOn = Day(JobBoards.Str(j, "date")),
    }.WithPay(JobBoards.Dec(j, "salary_min"), JobBoards.Dec(j, "salary_max"), "USD", "yearly"), JobBoards.Regions(JobBoards.Str(j, "location"))));

    public static List<FoundVacancy> WeWorkRemotely(string xml)
    {
        var list = new List<FoundVacancy>();
        foreach (var item in XDocument.Parse(xml).Descendants("item"))
        {
            string? V(string name) => item.Element(name)?.Value.Trim();
            var title = V("title") ?? ""; // "Company: Role"
            var colon = title.IndexOf(": ", StringComparison.Ordinal);
            list.Add(new(new VacancyFacts
            {
                Title = colon > 0 ? title[(colon + 2)..] : title, Company = colon > 0 ? title[..colon] : null, Source = "We Work Remotely", Format = WorkFormat.Remote, Url = V("guid") ?? V("link"),
                Description = JobBoards.Text(V("description")), Occupation = V("category"), Skills = Tags((V("skills") ?? "").Split(',').Select(s => Regex.Replace(s.Trim(), "^and ", ""))),
                Employment = Employment([V("type")]), Contract = Contract([V("type")]), PostedOn = Day(V("pubDate")),
            }, JobBoards.Regions(V("region"))));
        }
        return list;
    }

    // ── Shared ────────────────────────────────────────────────────

    /// <summary>One item in a wrong shape is left out; an answer in a wrong shape is an error of the source.</summary>
    private static List<FoundVacancy> Jobs(string json, Func<JsonElement, FoundVacancy?> read)
    {
        using var doc = JsonDocument.Parse(json);
        var jobs = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement : doc.RootElement.GetProperty("jobs");
        var list = new List<FoundVacancy>();
        foreach (var j in jobs.EnumerateArray())
            try { if (read(j) is { } v) list.Add(v); }
            catch (Exception e) when (e is InvalidOperationException or FormatException or ArgumentException) { }
        return list;
    }

    private static VacancyFacts WithPay(this VacancyFacts f, decimal? min, decimal? max, string? currency, string? period)
    {
        PayPeriod? per = period?.ToLowerInvariant() switch { "hourly" or "hour" => PayPeriod.Hour, "monthly" or "month" => PayPeriod.Month, "yearly" or "annual" or "year" => PayPeriod.Year, _ => null };
        return (min ?? max) is null ? f : f with { SalaryFrom = min, SalaryTo = max < min ? null : max, Currency = currency, SalaryPer = per };
    }

    private static bool Any(IEnumerable<string?> kinds, params string[] words) => kinds.Any(k => words.Any(w => k?.Contains(w, StringComparison.OrdinalIgnoreCase) == true));
    private static EmploymentKind? Employment(IEnumerable<string?> kinds) => Any(kinds, "full") ? EmploymentKind.FullTime : Any(kinds, "part") ? EmploymentKind.PartTime : null;
    private static ContractKind? Contract(IEnumerable<string?> kinds) => Any(kinds, "contract", "freelance") ? ContractKind.Contractor : null;
    private static DateOnly? Day(string? text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? DateOnly.FromDateTime(d.UtcDateTime) : null;
    private static List<string>? Tags(IEnumerable<string> tags) =>
        tags.Select(t => t.Trim()).Where(t => t.Length is > 0 and <= 100).Take(VacancyRules.MaxList).ToList() is { Count: > 0 } list ? list : null;

    /// <summary>Remote OK sends UTF-8 read as Latin-1 ("hasnâ€™t"): turned back when it is certain.</summary>
    public static string Repaired(string text)
    {
        if (!text.Any(ch => ch is >= '\u0080' and <= '\u009f') || text.Any(ch => ch > '\u00ff')) return text;
        try { return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(Encoding.Latin1.GetBytes(text)); }
        catch (DecoderFallbackException) { return text; }
    }

    /// <summary>
    /// Whether people living in the user's country are taken: true or false only when the source says so.
    /// The rules for places that include Israel ("EMEA", "Middle East") and for "US citizens only" in the text are known; for another country only its name counts.
    /// </summary>
    public static bool? TakesPeopleFrom(string country, FoundVacancy v)
    {
        if (country.Length == 0) return null;
        // "Remote" names no place
        var regions = v.Regions?.Where(r => !r.Equals("Remote", StringComparison.OrdinalIgnoreCase)).ToList();
        bool? stated = v.Regions is null || (v.Regions.Count > 0 && regions!.Count == 0) ? null
            : regions!.Count == 0 || regions.Any(r => JobFit.HasWord(r, country) || Regex.IsMatch(r, @"\b(worldwide|anywhere|global)\b", RegexOptions.IgnoreCase)) ? true : null;
        if (!country.Equals("Israel", StringComparison.OrdinalIgnoreCase)) return stated;
        var fit = WorkerLocation.Check(regions, $"{v.Facts.Title}\n{v.Facts.Description}").Fit;
        if (fit == LocationFit.Excluded) return false;
        return stated ?? (fit == LocationFit.Open && regions is { Count: > 0 } ? true : null);
    }
}

/// <summary>Opens the job boards. Replaced by a fake in tests.</summary>
public interface IVacancyFetcher
{
    Task<string> GetAsync(string url, CancellationToken ct);
    /// <summary>The page's answer code.</summary>
    Task<int> StatusAsync(string url, CancellationToken ct);
}

public sealed class VacancyFetcher(HttpClient http) : IVacancyFetcher
{
    public Task<string> GetAsync(string url, CancellationToken ct) => http.GetStringAsync(url, ct);
    public async Task<int> StatusAsync(string url, CancellationToken ct)
    {
        using var res = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        return (int)res.StatusCode;
    }
}

/// <summary>What the boards answered lately, for all users and profiles together, so none is asked too often.</summary>
public sealed class VacancyFeeds
{
    /// <summary>A board that failed is left alone for this long.</summary>
    private static readonly TimeSpan AfterFailure = TimeSpan.FromMinutes(5);
    private readonly Dictionary<string, (DateTime At, List<FoundVacancy>? Found, string? Error)> _answers = [];

    public async Task<(List<FoundVacancy> Found, string? Error)> SearchAsync(IVacancyFetcher fetcher, VacancySource source, JobCriteria criteria, DateTime nowUtc, CancellationToken ct)
    {
        var found = new List<FoundVacancy>(); string? error = null;
        // One address of a board after another; the boards themselves are asked at the same time
        foreach (var url in source.Urls(criteria))
        {
            var answer = await Ask(url);
            if (answer.Found is not null) found.AddRange(answer.Found); else error = answer.Error;
        }
        return (found, error);

        async Task<(DateTime At, List<FoundVacancy>? Found, string? Error)> Ask(string url)
        {
            lock (_answers)
            {
                foreach (var old in _answers.Where(x => nowUtc - x.Value.At > TimeSpan.FromDays(1)).Select(x => x.Key).ToList()) _answers.Remove(old);
                if (_answers.TryGetValue(url, out var saved) && nowUtc >= saved.At && nowUtc - saved.At < (saved.Found is null ? AfterFailure : source.Every)) return saved;
            }
            (DateTime, List<FoundVacancy>?, string?) answer;
            try { answer = (nowUtc, source.Parse(await fetcher.GetAsync(url, ct)), null); }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                answer = (nowUtc, null, e switch
                {
                    HttpRequestException { StatusCode: { } code } => $"answered with error {(int)code}",
                    HttpRequestException => "could not be reached",
                    OperationCanceledException => "did not answer in time",
                    _ => "answered in an unexpected form",
                });
            }
            lock (_answers) _answers[url] = answer;
            return answer;
        }
    }
}
