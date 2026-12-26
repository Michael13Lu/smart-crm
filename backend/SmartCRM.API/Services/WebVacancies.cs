using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using SmartCRM.Core.Entities;

namespace SmartCRM.API.Services;

/// <summary>A page a search engine knows. <paramref name="On"/>: its estimate of when the page was published or changed.</summary>
public sealed record WebPage(string? Title, string Url, string? Text, DateOnly? On);

/// <summary>A web search engine. Replaced by a fake in tests.</summary>
public interface IWebSearch
{
    bool IsReady { get; }
    Task<List<WebPage>> SearchAsync(string query, IReadOnlyList<string> domains, CancellationToken ct);
}

/// <summary>Tavily: 1,000 searches a month are free and need no card. Off until TAVILY_API_KEY is set.</summary>
public sealed class TavilySearch(HttpClient http) : IWebSearch
{
    public const string Key = "TAVILY_API_KEY";
    private static string? ApiKey => Environment.GetEnvironmentVariable(Key) is { } k && !string.IsNullOrWhiteSpace(k) ? k.Trim() : null;
    public bool IsReady => ApiKey is not null;

    public async Task<List<WebPage>> SearchAsync(string query, IReadOnlyList<string> domains, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.tavily.com/search")
        {
            // One credit. max_age_hours -1: only what the engine already has, no site is opened because of us
            Content = JsonContent.Create(new { query, search_depth = "basic", max_results = 20, time_range = "month", include_published_date = true, max_age_hours = -1, include_domains = domains }),
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ApiKey);
        using var res = await http.SendAsync(req, ct);
        res.EnsureSuccessStatusCode();
        return Parse(await res.Content.ReadAsStringAsync(ct));
    }

    public static List<WebPage> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("results").EnumerateArray().Where(r => JobBoards.Str(r, "url") is not null).Select(r => new WebPage(
            JobBoards.Str(r, "title"), JobBoards.Str(r, "url")!, JobBoards.Str(r, "content"),
            DateTimeOffset.TryParse(JobBoards.Str(r, "published_date"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var on) ? DateOnly.FromDateTime(on.UtcDateTime) : null)).ToList();
    }
}

/// <summary>
/// Vacancies a web search finds. Smart CRM never opens the sites: it takes the title, the link and the few lines the search
/// engine shows. Only pages of one vacancy count; lists of vacancies are left out.
/// </summary>
public sealed class WebVacancies(IWebSearch web, ILogger<WebVacancies> log)
{
    private sealed record Site(string Domain, string Name, Regex Page, Func<Match, string> Url);
    private static Regex R(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // Not here on purpose: Drushim, Homeless and ORS forbid collecting their data by programs, LinkedIn closes itself to them;
    // Greenhouse and Lever gave jobs all over the world for searches in Hebrew, many already closed
    // An address is written as in the job alert emails, so one vacancy is not saved twice
    private static readonly Site[] Sites =
    [
        new("alljobs.co.il", "AllJobs", R(@"alljobs\.co\.il/(?:m/p/jobs/|.*[?&]JobID=)(\d+)"), m => $"https://www.alljobs.co.il/Search/UploadSingle.aspx?JobID={m.Groups[1].Value}"),
        new("jobmaster.co.il", "JobMaster", R(@"jobmaster\.co\.il/.*[?&]key=(\d+)"), m => $"https://www.jobmaster.co.il/jobs/checknum.asp?key={m.Groups[1].Value}"),
        new("il.indeed.com", "Indeed", R(@"il\.indeed\.com/.*[?&]jk=([0-9a-f]{12,20})"), m => $"https://il.indeed.com/viewjob?jk={m.Groups[1].Value}"),
        new("comeet.com", "Comeet", R(@"^(https?://(?:www\.)?comeet\.com/jobs/[^/?#]+/[^/?#]+/[^/?#]+/[^/?#]+)"), m => m.Groups[1].Value),
    ];
    public static readonly IReadOnlyList<string> Domains = Sites.Select(s => s.Domain).ToList();
    public static readonly IReadOnlyList<string> Names = Sites.Select(s => s.Name).ToList();

    /// <summary>The user's own searches in one profile, at most.</summary>
    public const int MaxQueries = 8;
    /// <summary>With this many a day the free month (1,000) is never used up.</summary>
    public const int MaxADay = 30;
    private static readonly TimeSpan Every = TimeSpan.FromHours(12);
    private const int MaxAgeDays = 30;

    private readonly Dictionary<string, (DateTime At, List<WebPage> Pages)> _answers = [];
    private DateOnly _day;
    private int _asked;

    public bool IsReady => web.IsReady;

    /// <summary>What is searched for: the user's own words, otherwise words made of the profile (for Israel, in Hebrew).</summary>
    public static List<string> Queries(JobProfile p)
    {
        if (p.Search.WebQueries.Count > 0) return p.Search.WebQueries.Take(MaxQueries).ToList();
        var c = p.Criteria;
        if (!c.Country.Equals("Israel", StringComparison.OrdinalIgnoreCase)) return [];
        const string jobs = "דרושים", home = "עבודה מהבית";
        var remote = c.Formats.Count == 0 || c.Formats.Contains(WorkFormat.Remote);
        var place = remote ? home : c.Cities.FirstOrDefault() ?? "";
        if (c.Occupations.Count > 0) return c.Occupations.Take(MaxQueries).Select(o => $"{jobs} {o} {place}".Trim()).ToList();
        List<string> list = [$"{jobs} משמרת ערב {place}", $"{jobs} משרה חלקית שעות גמישות {place}", $"{jobs} עבודה בסופי שבוע {place}", $"{jobs} נציג שירות בכתב צ'אט {place}", $"{jobs} תמיכה טכנית משמרות {place}"];
        if (c.Languages.Any(l => l.Language.Equals("Russian", StringComparison.OrdinalIgnoreCase))) list.Add($"{jobs} דוברי רוסית {place}");
        return list.Select(q => q.Trim()).ToList();
    }

    public async Task<(List<FoundVacancy> Found, string? Note, string? Error)> SearchAsync(JobProfile p, DateTime nowUtc, CancellationToken ct)
    {
        if (!web.IsReady) return ([], "the web search is not switched on: its key is missing on the server", null);
        var queries = Queries(p);
        if (queries.Count == 0) return ([], "write in the profile what to search for", null);
        var pages = new List<WebPage>(); string? error = null; var skipped = 0;
        foreach (var query in queries)
        {
            var key = query.ToLowerInvariant();
            lock (_answers)
            {
                foreach (var old in _answers.Where(x => nowUtc - x.Value.At > Every).Select(x => x.Key).ToList()) _answers.Remove(old);
                if (_answers.TryGetValue(key, out var saved)) { pages.AddRange(saved.Pages); continue; }
                var today = DateOnly.FromDateTime(nowUtc);
                if (_day != today) (_day, _asked) = (today, 0);
                if (_asked >= MaxADay) { skipped++; continue; }
                _asked++;
            }
            try
            {
                var answer = await web.SearchAsync(query, Domains, ct);
                lock (_answers) _answers[key] = (nowUtc, answer);
                pages.AddRange(answer);
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                var code = (e as HttpRequestException)?.StatusCode;
                // Never the key in the log
                log.LogWarning("Find job: the web search failed: {Error}", code is { } c ? (int)c : e.GetType().Name);
                error = code switch
                {
                    HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "the key of the web search was not accepted",
                    HttpStatusCode.TooManyRequests or (HttpStatusCode)432 or (HttpStatusCode)433 => "the free limit of the web search is used up",
                    { } other => $"answered with error {(int)other}",
                    _ => e is OperationCanceledException ? "did not answer in time" : e is HttpRequestException ? "could not be reached" : "answered in an unexpected form",
                };
                break;
            }
        }
        var (found, lists, aged, closed) = Vacancies(pages, DateOnly.FromDateTime(nowUtc));
        var note = $"{queries.Count} searches" + (lists > 0 ? $", {lists} pages were not one vacancy" : "") + (aged > 0 ? $", {aged} older than {MaxAgeDays} days" : "") + (closed > 0 ? $", {closed} no longer open" : "")
                   + (skipped > 0 ? $", {skipped} searches wait for tomorrow (at most {MaxADay} a day)" : "");
        return (found, note, error);
    }

    public static (List<FoundVacancy> Found, int NotOne, int Old, int Closed) Vacancies(IEnumerable<WebPage> pages, DateOnly today)
    {
        var found = new Dictionary<string, FoundVacancy>(); int lists = 0, old = 0, closed = 0;
        foreach (var page in pages.DistinctBy(x => x.Url))
        {
            var (site, match) = Sites.Select(s => (s, s.Page.Match(page.Url))).FirstOrDefault(x => x.Item2.Success);
            var text = Regex.Replace(WebUtility.HtmlDecode(page.Text ?? ""), @"[ \t]+", " ").Trim();
            if (site is null || Title(page.Title, text) is not { } title) { lists++; continue; }
            if (page.On < today.AddDays(-MaxAgeDays)) { old++; continue; }
            bool open;
            if (site.Name == "AllJobs") (title, text, open) = OfAllJobs(title, text);
            else open = !NotOpen.IsMatch(text);
            if (!open) { closed++; continue; }
            var url = site.Url(match);
            // The date is the engine's guess about the page, so it is told in words and not saved as the day of publishing
            var about = $"{Mark}, {(text.Length > 0 ? "only a part of the text" : "which showed no text of this vacancy")}. {(page.On is { } on ? $"Page date by the search engine: {on:yyyy-MM-dd}." : "Its date is not known.")} Check that it is still open.]";
            found.TryAdd(url, new(new VacancyFacts { Title = title, Url = url, Source = site.Name, Description = $"{(text.Length > 1500 ? text[..1500] + "…" : text)}\n\n{about}".Trim() }, null));
        }
        return ([.. found.Values], lists, old, closed);
    }

    /// <summary>What Smart CRM itself writes under the text; a description that starts with it has no text of the vacancy.</summary>
    public const string Mark = "[Found by a web search";
    private static readonly Regex NotOpen = R("לא אקטואלי");
    private static readonly Regex AfterVacancy = R("משרות דומות|הגשת מועמדות|שליחת קורות חיים או הגשת|אירעה שגיאה|דיווח על תוכן");

    /// <summary>
    /// AllJobs shows other vacancies on the same page, and the engine mixes pieces of them in ("[...]" stands between pieces).
    /// Only the piece with the vacancy's own title is about it, from the title on; the employer's "no longer relevant" stands right before it.
    /// </summary>
    private static (string Title, string Text, bool Open) OfAllJobs(string title, string text)
    {
        var pieces = text.Split("[...]").Select(x => Regex.Replace(x, @"\s+", " ").Trim()).ToList();
        // The page's title ends with the city, " בתל אביב", and the text has the title without it
        for (var name = Regex.Replace(title, @"\s+", " "); name.Length >= 5;)
        {
            foreach (var piece in pieces)
            {
                var at = piece.IndexOf(name, StringComparison.OrdinalIgnoreCase);
                if (at < 0) continue;
                var end = AfterVacancy.Match(piece, at + name.Length);
                return (name, end.Success ? piece[at..end.Index].Trim() : piece[at..], !NotOpen.IsMatch(piece[Math.Max(0, at - 40)..at]));
            }
            var city = name.LastIndexOf(" ב", StringComparison.Ordinal);
            if (city < 0) break;
            name = name[..city].TrimEnd();
        }
        return (title, "", true);
    }

    /// <summary>"דרושים » Students » The job" → the job. Some pages come with the site's name for a title: then the first line of the text.</summary>
    private static string? Title(string? title, string text)
    {
        var t = WebUtility.HtmlDecode(title ?? "").Split('»')[^1].Trim();
        t = Regex.Replace(t, @"\s*\|\s*AllJobs\b.*$|^דרושים\s+(?=\S)", "", RegexOptions.IgnoreCase | RegexOptions.Singleline).Trim();
        t = Regex.Replace(t, @"\s*[|–-]\s*(?:AllJobs|JobMaster|ג'וב ?מאסטר|Indeed(?:\.com)?|Comeet)\s*$", "", RegexOptions.IgnoreCase).Trim();
        if (t.Length < 3 || Regex.IsMatch(t, @"^[\w.-]+\.(?:co\.il|com|co|io)$|^(?:AllJobs|JobMaster|דרושים)$", RegexOptions.IgnoreCase))
            t = text.Split('\n').Select(l => l.Trim(' ', '#', '*')).FirstOrDefault(l => l.Length >= 5) ?? "";
        return t.Length < 3 ? null : t.Length <= 200 ? t : t[..199].TrimEnd() + "…";
    }
}
