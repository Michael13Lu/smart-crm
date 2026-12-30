using System.Net;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Services;

/// <summary>
/// Job alerts that boards send by email. AllJobs, LinkedIn and others do not let programs read their sites, but they mail
/// the vacancies the user asked them for: every link to a vacancy in such an email becomes one vacancy.
/// </summary>
public static class VacancyMailParser
{
    /// <param name="Link">A link to one vacancy.</param>
    /// <param name="Url">The clean address made of what the link matched.</param>
    /// <param name="Sender">The domain its emails come from, when it is not the site's own.</param>
    /// <param name="Subject">Finds the job in the subject, for boards that send one vacancy in an email.</param>
    /// <param name="Above">Reads the vacancy out of the email above its link, for boards whose link is only a button under it; null when the email looks different.</param>
    private sealed record Board(string Domain, string Name, Regex Link, Func<Match, string> Url, string? Sender = null, Func<string, VacancyFacts?>? Above = null, Regex? Subject = null)
    {
        public IEnumerable<string> Senders => Sender is null ? [Domain] : [Domain, Sender];
    }

    private const RegexOptions Opts = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static Regex R(string pattern) => new(pattern, Opts);

    private static readonly Board[] Boards =
    [
        new("alljobs.co.il", "AllJobs", R(@"^https?://(?:[\w-]+\.)*alljobs\.co\.il/.*[?&]JobID=(\d+)"), m => $"https://www.alljobs.co.il/Search/UploadSingle.aspx?JobID={m.Groups[1].Value}", "alljob.co.il", AllJobsRow),
        new("drushim.co.il", "Drushim", R(@"^https?://(?:[\w-]+\.)*drushim\.co\.il/job/(\d+(?:/[0-9a-z]+)?)"), m => $"https://www.drushim.co.il/job/{m.Groups[1].Value}/"),
        new("jobmaster.co.il", "JobMaster", R(@"^https?://(?:[\w-]+\.)*jobmaster\.co\.il/.*[?&]key=(\d+)"), m => $"https://www.jobmaster.co.il/jobs/checknum.asp?key={m.Groups[1].Value}", Above: JobMasterText, Subject: R(@"^\s*דרוש/ה:\s*(.{3,})$")),
        new("linkedin.com", "LinkedIn", R(@"^https?://(?:[\w-]+\.)*linkedin\.com/(?:comm/)?jobs/view/(?:[^/?#]*-)?(\d{6,})"), m => $"https://www.linkedin.com/jobs/view/{m.Groups[1].Value}/"),
        new("indeed.com", "Indeed", R(@"^https?://(?:([a-z]{2})\.)?(?:[\w-]+\.)*indeed\.com/.*[?&]jk=([0-9a-f]{12,20})"), m => $"https://{(m.Groups[1].Success ? m.Groups[1].Value : "www")}.indeed.com/viewjob?jk={m.Groups[2].Value}"),
        new("glassdoor.com", "Glassdoor", R(@"^https?://(?:[\w-]+\.)*glassdoor\.[a-z.]+/.*[?&](?:jobListingId|jl)=(\d+)"), m => $"https://www.glassdoor.com/job-listing/j?jl={m.Groups[1].Value}"),
        // Their links carry a code of the person the email was sent to: only the vacancy's number is kept
        new("glatjobs.co.il", "GlatJobs", R(@"^https?://(?:[\w-]+\.)*glatjobs\.co\.il/Job/JobView\?(?:[^#]*&)?id=(\d+)"), m => $"https://www.glatjobs.co.il/Job/JobView?id={m.Groups[1].Value}"),
        // The form of their links is not known for certain: a page about a job with a number in its address
        new("jobspace.co.il", "JOB SPACE", R(@"^https?://(?:[\w-]+\.)*jobspace\.co\.il/[^#]*job[^#]*\d{3,}[^#]*"), m => m.Value),
    ];

    /// <summary>The senders whose emails are opened; no other email is.</summary>
    public static readonly IReadOnlyList<string> Domains = Boards.SelectMany(b => b.Senders).ToList();
    public static readonly IReadOnlyList<string> Names = Boards.Select(b => b.Name).ToList();

    private static readonly Regex Anchor = new(@"<a\b[^>]*?href\s*=\s*[""'](?<href>[^""']+)[""'][^>]*>(?<text>.*?)</a>", Opts | RegexOptions.Singleline);
    private static readonly Regex PlainUrl = R(@"https?://[^\s<>""')\]]+");
    /// <summary>The real address inside a tracking one, as "…%3A%2F%2Fsite…" in its path or a parameter.</summary>
    private static readonly Regex Wrapped = R(@"https?(?::|%3A)%2F%2F[^/&\s""'<>]+");
    private static readonly Regex Tags = new(@"<(?:style|script)\b.*?</(?:style|script)>|<[^>]+>", Opts | RegexOptions.Singleline);
    /// <summary>Links and buttons that say nothing about the job.</summary>
    private static readonly Regex Generic = R(@"^(?:view|see|open|apply|details|more|read|click|easy apply|job|לפרטים|לצפייה|צפה|צפייה|צפיה|לחצו|לחץ|שלח|שליחת|הגש|הגשת|למשרה|לכל|פרטים|קרא|עוד)\b.{0,25}$|^(?:לחצו|לחץ|לחצי|הקליקו) כאן\b");

    private static readonly Regex CellEnd = R(@"</td\s*>");
    private static readonly Regex BlockTag = R(@"</?(?:div|p|td|tr|table|br|h\d|li|ul)\b[^>]*>");

    /// <summary>AllJobs: a row of a table with the job, the company, the area and a "details" link. The job is cut short by AllJobs.</summary>
    private static VacancyFacts? AllJobsRow(string above)
    {
        var row = above.LastIndexOf("<tr", StringComparison.OrdinalIgnoreCase);
        if (row < 0) return null;
        // The last part is the beginning of the cell with the link
        var cells = CellEnd.Split(above[row..]).SkipLast(1).Select(Text).ToList();
        if (cells.Count < 3 || cells[0].Length < 3) return null;
        var area = cells[2];
        var home = area.Contains("עבודה מהבית");
        return new()
        {
            Title = cells[0], Company = cells[1].Length > 0 ? cells[1] : null, Format = home ? WorkFormat.Remote : null,
            City = home || area.Length == 0 || area.Contains("מספר אזורים") ? null : area, Description = string.Join(" · ", cells.Take(3).Where(c => c.Length > 0)),
        };
    }

    /// <summary>JobMaster: the job, "city | full time", then the whole text of the vacancy, and only then the link.</summary>
    private static VacancyFacts? JobMasterText(string above)
    {
        const string heading = "תיאור המשרה";
        var at = above.LastIndexOf(heading, StringComparison.Ordinal);
        if (at < 0) return null;
        var lines = BlockTag.Split(above[..at]).Select(Text).Where(l => l.Length > 0).TakeLast(2).ToList();
        if (lines.Count < 2 || !lines[1].Contains('|')) return null;
        var place = lines[1].Split('|', 2, StringSplitOptions.TrimEntries);
        return new()
        {
            Title = lines[0], City = place[0].Length > 0 ? place[0] : null, Description = $"{lines[1]}\n{Text(above[(at + heading.Length)..]).TrimStart(':', ' ')}",
            Employment = place[1] switch { "משרה מלאה" => EmploymentKind.FullTime, "משרה חלקית" => EmploymentKind.PartTime, _ => null },
        };
    }

    private static Board? BoardOf(string from)
    {
        var domain = from[(from.LastIndexOf('@') + 1)..].Trim().TrimEnd('>').ToLowerInvariant();
        return Boards.FirstOrDefault(b => b.Senders.Any(s => domain == s || domain.EndsWith("." + s)));
    }
    public static bool IsBoard(string from) => BoardOf(from) is not null;

    public static List<FoundVacancy> Parse(MailItem mail)
    {
        if (BoardOf(mail.From) is not { } board) return [];
        var html = !string.IsNullOrWhiteSpace(mail.Html);
        var body = (html ? mail.Html : mail.Text) ?? "";
        var links = new List<(int At, int End, string Url, string Title)>();
        foreach (Match m in (html ? Anchor : PlainUrl).Matches(body))
        {
            var href = WebUtility.HtmlDecode(html ? m.Groups["href"].Value : m.Value).Trim();
            if (Wrapped.Match(href) is { Success: true } inner) href = Uri.UnescapeDataString(inner.Value);
            // AllJobs leads through a page of its own, with the vacancy's path in a parameter: "…Redirect.aspx?…&P=%2FSearch%2F…%3FJobID%3D1"
            if (board.Link.Match(href) is not { Success: true } job && (job = board.Link.Match(Uri.UnescapeDataString(href))) is not { Success: true }) continue;
            // In a plain email the title is the line above the link
            var title = html ? Text(m.Groups["text"].Value) : body[..m.Index].TrimEnd().Split('\n')[^1].Trim();
            links.Add((m.Index, m.Index + m.Length, board.Url(job), title));
        }

        var groups = links.GroupBy(l => VacancyRules.UrlKey(l.Url)).ToList();
        var starts = groups.Select(g => g.Min(l => l.At)).Order().ToList();
        var list = new List<FoundVacancy>();
        foreach (var g in groups)
        {
            var first = g.MinBy(l => l.At);
            if (board.Above?.Invoke(body[..first.At]) is { } read)
            {
                list.Add(new(read with { Title = Cut(read.Title, 200), Url = first.Url, Source = board.Name, PostedOn = DateOnly.FromDateTime(mail.Date) }, null));
                continue;
            }
            var next = starts.FirstOrDefault(s => s > first.At, body.Length);
            // The text around the vacancy as it stands: company, city and hours are in it, but not marked as such
            var block = Text(body[first.End..Math.Max(first.End, next)]);
            var alone = groups.Count == 1 && board.Subject?.Match(mail.Subject) is { Success: true } named ? named.Groups[1].Value.Trim() : null;
            // One vacancy with a button under it: its text stands above the button, and under it only the board's own words
            if (alone is not null) block = Text(body[..first.At]);
            var title = alone ?? g.Select(l => l.Title).Where(t => t.Length >= 3 && !Generic.IsMatch(t)).OrderByDescending(t => t.Length).FirstOrDefault()
                        ?? (block.Length >= 10 ? Cut(block, 80) : $"Vacancy at {board.Name}");
            list.Add(new(new VacancyFacts { Title = Cut(title, 200), Url = first.Url, Source = board.Name, Description = block.Length > 0 ? Cut(block, 1500) : null, PostedOn = DateOnly.FromDateTime(mail.Date) }, null));
        }
        return list;
    }

    private static string Cut(string s, int max) => s.Length <= max ? s : s[..(max - 1)].TrimEnd() + "…";
    private static string Text(string html) => Regex.Replace(WebUtility.HtmlDecode(Tags.Replace(html, " ")), @"\s+", " ").Trim();
}

/// <summary>Reads the mailbox the user connected in Settings: only emails of the job boards, of the last days, nothing in it is changed.</summary>
public sealed class VacancyMail(AppDbContext db, IMailboxReader reader, SecretBox secrets, ILogger<VacancyMail> log)
{
    /// <summary>How far back the first search of a profile looks. The next ones start where the last good one ended.</summary>
    private static readonly TimeSpan LookBack = TimeSpan.FromDays(7);
    /// <summary>An email can arrive while the mailbox is being read; a vacancy already saved is not saved twice.</summary>
    private static readonly TimeSpan Overlap = TimeSpan.FromHours(3);
    private const int MaxEmails = 500;

    public Task<bool> IsConnected(string userId, CancellationToken ct) => db.JobMailboxes.AnyAsync(b => b.UserId == userId && b.Enabled, ct);

    public async Task<(List<FoundVacancy> Found, string? Note, string? Error)> SearchAsync(string userId, Guid profileId, DateTime nowUtc, CancellationToken ct)
    {
        if (await db.JobMailboxes.AsNoTracking().FirstOrDefaultAsync(b => b.UserId == userId && b.Enabled, ct) is not { } box) return ([], "no mailbox is connected in Settings", null);
        if (secrets.Decrypt(box.PasswordCipher) is not { } password) return ([], null, "the saved app password cannot be read: enter it again in Settings");
        try
        {
            var since = await ReadToAsync(box, profileId, ct) is { } last && last - Overlap > nowUtc - LookBack ? last - Overlap : nowUtc - LookBack;
            var found = new List<FoundVacancy>();
            var count = await reader.ReadFromAsync(box.Address, password, VacancyMailParser.Domains, since, MaxEmails, m => found.AddRange(VacancyMailParser.Parse(m)), ct);
            var note = count == 0 ? "no new emails from job boards"
                : found.Count == 0 ? $"{count} emails from job boards, but no vacancy could be read in them"
                : count > MaxEmails ? $"the newest {MaxEmails} of {count} emails from job boards" : $"{count} emails from job boards";
            return (found, note, null);
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            // Never the address or the password in the log
            log.LogWarning("Find job: the mailbox of user {UserId} failed: {Error}", userId, e is MailboxException ? e.Message : e.GetType().Name);
            return ([], null, e is MailboxException ? e.Message : "the mailbox could not be read");
        }
    }

    /// <summary>
    /// Up to when this profile has read this mailbox; null = read the last days again: another mailbox since then,
    /// or that search left vacancies for the next one.
    /// </summary>
    private async Task<DateTime?> ReadToAsync(JobMailbox box, Guid profileId, CancellationToken ct)
    {
        var runs = await db.JobSearchRuns.AsNoTracking().Where(r => r.UserId == box.UserId && r.ProfileId == profileId).OrderByDescending(r => r.StartedAt).Take(20).ToListAsync(ct);
        var last = runs.FirstOrDefault(r => r.Report.Sources.Any(s => s.ReadTo is not null));
        return last is null || last.Report.LeftOut > 0 || last.StartedAt < box.UpdatedAt ? null : last.Report.Sources.First(s => s.ReadTo is not null).ReadTo;
    }
}
