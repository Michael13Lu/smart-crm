using System.Net;
using System.Text.RegularExpressions;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using MailKit.Security;
using Microsoft.EntityFrameworkCore;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Services;

/// <summary>One job-alert email from a platform.</summary>
public sealed record MailItem(long Uid, string From, string Subject, DateTime Date, string? Html, string? Text);

/// <summary>What one look into the mailbox found: platform emails after the last one read.</summary>
public sealed record MailFetch(long UidValidity, long? LastUid, IReadOnlyList<MailItem> Items);

/// <summary>A problem worth showing to the user as it is ("the mailbox did not accept the app password").</summary>
public sealed class MailboxException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Reads the inbox. Only emails from the platforms are downloaded; nothing in the mailbox is changed.</summary>
public interface IMailboxReader
{
    /// <param name="afterUid">The last message already read; null the first time (then mail since <paramref name="sinceUtc"/>).</param>
    Task<MailFetch> FetchAsync(string address, string password, long? afterUid, long? uidValidity, DateTime sinceUtc,
        CancellationToken ct = default);

    /// <summary>
    /// Hands over the emails from these senders' domains that arrived since the given moment, the newest first (Find job); no other email is opened.
    /// One at a time: alerts come by the hundred, and all of them at once would not fit in the server's memory.
    /// </summary>
    /// <returns>How many there were; more than <paramref name="max"/> means the oldest were not opened.</returns>
    Task<int> ReadFromAsync(string address, string password, IReadOnlyList<string> domains, DateTime sinceUtc, int max, Action<MailItem> read, CancellationToken ct = default);
}

/// <summary>IMAP over SSL (Gmail: imap.gmail.com with an app password). The inbox is opened read-only.</summary>
public sealed class ImapMailboxReader : IMailboxReader
{
    private const int MaxEmails = 50;

    public static string HostFor(string address)
    {
        var domain = address[(address.LastIndexOf('@') + 1)..].Trim().ToLowerInvariant();
        return domain switch
        {
            "gmail.com" or "googlemail.com" => "imap.gmail.com",
            "outlook.com" or "hotmail.com" or "live.com" or "msn.com" => "outlook.office365.com",
            "yahoo.com" => "imap.mail.yahoo.com",
            _ => "imap." + domain,
        };
    }

    public async Task<MailFetch> FetchAsync(string address, string password, long? afterUid, long? uidValidity, DateTime sinceUtc,
        CancellationToken ct = default)
    {
        using var client = new ImapClient { Timeout = 30_000 };
        var inbox = await OpenInboxAsync(client, address, password, ct);
        var validity = (long)inbox.UidValidity;
        // A new UIDVALIDITY means the old numbers mean nothing: start again from the date
        var after = uidValidity == validity ? afterUid : null;

        SearchQuery query = after is { } a
            ? SearchQuery.Uids(new UniqueIdRange(new UniqueId((uint)Math.Min(a + 1, uint.MaxValue)), UniqueId.MaxValue))
            : SearchQuery.DeliveredAfter(sinceUtc.Date.AddDays(-1));
        var uids = (await inbox.SearchAsync(query, ct)).Where(u => after is null || u.Id > after).ToList();
        var last = uids.Count > 0 ? uids.Max(u => (long)u.Id) : after ?? (inbox.UidNext is { } next ? next.Id - 1 : null);

        var items = new List<MailItem>();
        if (uids.Count > 0)
        {
            var newest = uids.OrderByDescending(u => u.Id).Take(MaxEmails).ToList();
            var summaries = await inbox.FetchAsync(newest, MessageSummaryItems.Envelope | MessageSummaryItems.UniqueId, ct);
            foreach (var s in summaries)
            {
                var from = s.Envelope?.From.Mailboxes.FirstOrDefault()?.Address ?? "";
                if (JobMailParser.SourceOf(from) is null) continue; // only the platforms' emails are opened
                var message = await inbox.GetMessageAsync(s.UniqueId, ct);
                items.Add(new MailItem(s.UniqueId.Id, from, message.Subject ?? "", message.Date.UtcDateTime,
                    message.HtmlBody, message.TextBody));
            }
        }
        await client.DisconnectAsync(true, ct);
        return new MailFetch(validity, last, items.OrderBy(i => i.Uid).ToList());
    }

    public async Task<int> ReadFromAsync(string address, string password, IReadOnlyList<string> domains, DateTime sinceUtc, int max, Action<MailItem> read, CancellationToken ct = default)
    {
        using var client = new ImapClient { Timeout = 30_000 };
        var inbox = await OpenInboxAsync(client, address, password, ct);
        var senders = domains.Select(d => (SearchQuery)SearchQuery.FromContains(d)).Aggregate((a, b) => a.Or(b));
        // The search knows only days: the hour is in the time the email arrived
        var days = await inbox.SearchAsync(SearchQuery.DeliveredAfter(sinceUtc.Date.AddDays(-1)).And(senders), ct);
        var uids = days.Count == 0 ? [] : (await inbox.FetchAsync(days, MessageSummaryItems.UniqueId | MessageSummaryItems.InternalDate, ct))
            .Where(s => s.InternalDate is not { } at || at.UtcDateTime >= sinceUtc).Select(s => s.UniqueId).OrderByDescending(u => u.Id).ToList();
        foreach (var uid in uids.Take(max))
        {
            var message = await inbox.GetMessageAsync(uid, ct);
            read(new MailItem(uid.Id, message.From.Mailboxes.FirstOrDefault()?.Address ?? "", message.Subject ?? "", message.Date.UtcDateTime, message.HtmlBody, message.TextBody));
        }
        await client.DisconnectAsync(true, ct);
        return uids.Count;
    }

    private static async Task<IMailFolder> OpenInboxAsync(ImapClient client, string address, string password, CancellationToken ct)
    {
        try
        {
            await client.ConnectAsync(HostFor(address), 993, SecureSocketOptions.SslOnConnect, ct);
            await client.AuthenticateAsync(address, password, ct);
        }
        catch (AuthenticationException ex)
        {
            throw new MailboxException("the mailbox did not accept the address and app password", ex);
        }
        catch (Exception ex) when (ex is System.Net.Sockets.SocketException or SslHandshakeException or ImapProtocolException or IOException)
        {
            throw new MailboxException("could not reach the mail server", ex);
        }
        await client.Inbox.OpenAsync(FolderAccess.ReadOnly, ct);
        return client.Inbox;
    }
}

/// <summary>
/// Turns a platform's job-alert email into listings: every link to a job page becomes one listing,
/// titled by the link's text, with the text up to the next job link as its description.
/// Emails without job links (account notices, newsletters) give nothing.
/// </summary>
public static class JobMailParser
{
    /// <param name="Programming">The part of a job link that files the job under programming; null if links do not show it.</param>
    private sealed record Platform(string Domain, string Source, Regex JobLink, Regex? Programming = null);

    private const RegexOptions Opts = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static readonly Platform[] Platforms =
    [
        new("guru.com", "Guru", new(@"^https?://(?:www\.)?guru\.com/(?:work/detail|jobs?/details?|d/jobs/id)/[^\s?#]+", Opts)),
        new("peopleperhour.com", "PeoplePerHour", new(@"^https?://(?:www\.)?peopleperhour\.com/freelance-jobs/[^\s?#]+", Opts),
            new(@"/freelance-jobs/technology-programming/", Opts)),
        new("upwork.com", "Upwork", new(@"^https?://(?:www\.)?upwork\.com/(?:jobs|freelance-jobs/apply)/[^\s?#]+", Opts)),
    ];

    /// <summary>Link texts that say nothing about the job.</summary>
    private static readonly HashSet<string> Generic = new(StringComparer.OrdinalIgnoreCase)
    {
        "view job", "view the job", "view project", "view details", "details", "apply", "apply now", "bid now", "bid",
        "send proposal", "submit a proposal", "see more", "more", "learn more", "view", "open", "here", "click here",
        "view all jobs", "see all jobs", "read more",
    };

    /// <summary>
    /// A tracking redirect carries the real link URL-encoded inside its own, e.g. PeoplePerHour's
    /// mailtrack.peopleperhour.com/CL0/https:%2F%2Fwww.peopleperhour.com%2Ffreelance-jobs%2F…/1/…
    /// or a "?url=https%3A%2F%2F…" parameter. The encoded part has no plain "/" or "&amp;".
    /// </summary>
    private static readonly Regex Wrapped = new(@"https?(?::|%3A)%2F%2F[^/&\s""'<>]+", Opts);
    /// <summary>Button texts left in a listing's description.</summary>
    private static readonly Regex Buttons = new(@"\b(?:send proposal|submit a proposal|apply now|bid now|view job)\b", Opts);
    /// <summary>"(#4533827)" after a PeoplePerHour title.</summary>
    private static readonly Regex TitleId = new(@"\s*\(#\d+\)\s*$", Opts);

    private static readonly Regex Anchor = new(@"<a\b[^>]*?href\s*=\s*[""'](?<href>[^""']+)[""'][^>]*>(?<text>.*?)</a>",
        Opts | RegexOptions.Singleline);
    private static readonly Regex PlainUrl = new(@"https?://[^\s<>""')\]]+", Opts);
    private static readonly Regex Tags = new(@"<(?:style|script)\b.*?</(?:style|script)>|<[^>]+>", Opts | RegexOptions.Singleline);
    private static readonly Regex Spaces = new(@"\s+");
    private static readonly Regex Fixed = new(
        @"(?<cur>US\$|\$|USD|€|EUR|£|GBP)\s?(?<a>\d{1,3}(?:,\d{3})+|\d+(?:\.\d+)?)(?<ak>k\b)?(?:\s?(?:-|–|to)\s?(?:US\$|\$|USD|€|EUR|£|GBP)?\s?(?<b>\d{1,3}(?:,\d{3})+|\d+(?:\.\d+)?)(?<bk>k\b)?)?",
        Opts);

    /// <summary>True for a platform whose listings come only from its emails (so only the start of each text is known).</summary>
    public static bool IsMailSource(string source) => Platforms.Any(p => p.Source == source);

    /// <summary>The platform an email comes from, by the sender's domain; null for anyone else.</summary>
    public static string? SourceOf(string from)
    {
        var at = from.LastIndexOf('@');
        if (at < 0) return null;
        var domain = from[(at + 1)..].Trim().TrimEnd('>').ToLowerInvariant();
        return Platforms.FirstOrDefault(p => domain == p.Domain || domain.EndsWith("." + p.Domain))?.Source;
    }

    public static IReadOnlyList<FeedProject> Parse(MailItem mail)
    {
        var platform = Platforms.FirstOrDefault(p => p.Source == SourceOf(mail.From));
        if (platform is null) return [];

        // (position in the text, url, title) of every job link, from the HTML or, without it, from the plain text
        var links = new List<(int At, int End, string Url, string Title)>();
        // Where every other link starts: the last listing's text ends at the next one (footer links)
        var others = new List<int>();
        string body;
        if (!string.IsNullOrWhiteSpace(mail.Html))
        {
            body = mail.Html;
            foreach (Match m in Anchor.Matches(body))
            {
                var url = Clean(WebUtility.HtmlDecode(m.Groups["href"].Value));
                if (url is null || !platform.JobLink.IsMatch(url)) { others.Add(m.Index); continue; }
                links.Add((m.Index, m.Index + m.Length, url, Text(m.Groups["text"].Value)));
            }
        }
        else
        {
            body = mail.Text ?? "";
            foreach (Match m in PlainUrl.Matches(body))
            {
                var url = Clean(m.Value);
                if (url is null || !platform.JobLink.IsMatch(url)) { others.Add(m.Index); continue; }
                // The title is the line above the link
                var before = body[..m.Index].TrimEnd().Split('\n');
                var title = before.Length > 0 ? before[^1].Trim() : "";
                links.Add((m.Index, m.Index + m.Length, url, title));
            }
        }

        var result = new List<FeedProject>();
        var groups = links.GroupBy(l => l.Url.ToLowerInvariant()).ToList();
        var starts = groups.Select(g => g.Min(l => l.At)).OrderBy(x => x).ToList();
        foreach (var g in groups)
        {
            var first = g.OrderBy(l => l.At).First();
            var url = first.Url;
            var title = g.Select(l => TitleId.Replace(l.Title, "")).Where(t => t.Length >= 6 && !Generic.Contains(t))
                            .OrderByDescending(t => t.Length).FirstOrDefault()
                        ?? FromSlug(url);
            // The listing's text runs from its first link to the next listing, or after its last link to the next other link
            var last = g.Max(l => l.End);
            var next = starts.FirstOrDefault(s => s > first.At);
            var end = next > first.End ? next : body.Length;
            var footer = others.FirstOrDefault(s => s >= last);
            if (footer >= last && footer > 0 && footer < end) end = footer;
            var block = Text(body[first.End..end]);
            if (block.StartsWith(title, StringComparison.OrdinalIgnoreCase)) block = block[title.Length..].TrimStart(' ', '-', '–', '·', '|');
            block = Spaces.Replace(Buttons.Replace(block, " "), " ").Trim();
            if (block.Length > 1500) block = block[..1499] + "…";
            result.Add(Listing(platform.Source, url, title, block, mail.Date) with
            {
                ProgrammingCategory = platform.Programming?.IsMatch(url) ?? false,
            });
        }
        return result;
    }

    private static FeedProject Listing(string source, string url, string title, string description, DateTime posted)
    {
        var text = $"{title}\n{description}";
        if (JobBoards.Pay(null, null, null, null, text) is { } rate)
            return new(source, ExternalId(url), title, description, url, [], rate.Type, rate.Min, rate.Max, rate.Currency,
                JobBoards.UsdRate(rate.Currency), null, null, posted, SkillsFromText: true);

        decimal? min = null, max = null; var currency = "USD";
        if (Fixed.Match(text) is { Success: true } m)
        {
            currency = m.Groups["cur"].Value.ToUpperInvariant() switch { "€" or "EUR" => "EUR", "£" or "GBP" => "GBP", _ => "USD" };
            var a = Number(m.Groups["a"].Value) * (m.Groups["ak"].Success ? 1000 : 1);
            var b = m.Groups["b"].Success ? Number(m.Groups["b"].Value) * (m.Groups["bk"].Success ? 1000 : 1) : null;
            // "$5-10k" means both are thousands
            if (b is not null && m.Groups["bk"].Success && !m.Groups["ak"].Success && a < 1000) a *= 1000;
            (min, max) = b is null ? (null, a) : (a, b);
        }
        return new(source, ExternalId(url), title, description, url, [], "fixed", min, max, currency,
            JobBoards.UsdRate(currency), null, null, posted, SkillsFromText: true);
    }

    /// <summary>The job's id from its link: the last long number, Upwork's "~01…" key, or else the slug.</summary>
    public static string ExternalId(string url)
    {
        var path = new Uri(url).AbsolutePath.TrimEnd('/');
        var key = Regex.Match(path, @"~[0-9a-z]+", Opts);
        var id = key.Success ? key.Value : Regex.Matches(path, @"\d{4,}").LastOrDefault()?.Value ?? path[(path.LastIndexOf('/') + 1)..];
        return id.Length <= 100 ? id : id[..100];
    }

    private static string FromSlug(string url)
    {
        var slug = new Uri(url).AbsolutePath.TrimEnd('/');
        slug = slug[(slug.LastIndexOf('/') + 1)..];
        slug = Regex.Replace(slug, @"[-_]?~?[0-9a-f]{6,}$|[-_]\d+$", "", Opts).Replace('-', ' ').Replace('_', ' ').Trim();
        return slug.Length == 0 ? "Job from email" : char.ToUpperInvariant(slug[0]) + slug[1..];
    }

    /// <summary>
    /// The link without its tracking query, taken out of a tracking redirect first; null for anything that is not http(s).
    /// </summary>
    private static string? Clean(string href)
    {
        if (Wrapped.Match(href) is { Success: true } inner) href = Uri.UnescapeDataString(inner.Value);
        if (!Uri.TryCreate(href.Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != "https" && uri.Scheme != "http")) return null;
        var url = uri.GetLeftPart(UriPartial.Path);
        return url.Length <= 1000 ? url : null;
    }

    private static string Text(string html) =>
        Spaces.Replace(WebUtility.HtmlDecode(Tags.Replace(html, " ")), " ").Trim();

    private static decimal? Number(string s) =>
        decimal.TryParse(s.Replace(",", ""), System.Globalization.NumberStyles.Number,
            System.Globalization.CultureInfo.InvariantCulture, out var d) && d > 0 ? d : null;
}

/// <summary>What reading one user's mailbox gave.</summary>
public sealed record MailRead(IReadOnlyList<FeedProject> Projects, int Emails, string? Error);

/// <summary>Reads one user's job-alert mailbox, if they connected one, and remembers where it stopped.</summary>
public sealed class JobMailService(AppDbContext db, IMailboxReader reader, SecretBox secrets, ILogger<JobMailService> log)
{
    /// <summary>The first look goes this far back.</summary>
    public static readonly TimeSpan FirstLookBack = TimeSpan.FromDays(3);

    /// <summary>
    /// Raise when <see cref="JobMailParser"/> reads emails differently: every mailbox then reads the last
    /// <see cref="FirstLookBack"/> again. Listings already found are not doubled (matched by platform and job id).
    /// 1: first reader. 2: links inside tracking redirects (PeoplePerHour), "$1.0k" budgets.
    /// 3: PeoplePerHour's programming jobs are kept without a matching skill or keyword.
    /// </summary>
    public const int ReaderVersion = 3;

    /// <summary>Null when the user has no mailbox or it is switched off. The caller saves.</summary>
    public async Task<MailRead?> ReadAsync(string userId, DateTime nowUtc, CancellationToken ct = default)
    {
        var box = await db.JobMailboxes.FirstOrDefaultAsync(b => b.UserId == userId && b.Enabled, ct);
        if (box is null) return null;
        box.LastCheckedAt = nowUtc;

        var password = secrets.Decrypt(box.PasswordCipher);
        if (password is null)
        {
            box.LastError = secrets.IsConfigured
                ? "the saved app password cannot be read: enter it again"
                : $"the server has no {SecretBox.KeyVariable}: mail cannot be read";
            return new([], 0, box.LastError);
        }

        try
        {
            // A newer reader starts again from the date, as on the first look
            var again = box.ReaderVersion < ReaderVersion;
            var fetch = await reader.FetchAsync(box.Address, password, again ? null : box.LastUid, again ? null : box.UidValidity,
                nowUtc - FirstLookBack, ct);
            var projects = fetch.Items.SelectMany(JobMailParser.Parse).ToList();
            box.UidValidity = fetch.UidValidity;
            box.LastUid = fetch.LastUid ?? box.LastUid;
            box.ReaderVersion = ReaderVersion;
            box.LastError = null;
            box.LastResult = $"{fetch.Items.Count} new emails from platforms, {projects.Count} listings read";
            return new(projects, fetch.Items.Count, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Never the address or the password in the log
            log.LogWarning("Job mailbox of user {UserId} failed: {Error}", userId, ex is MailboxException ? ex.Message : ex.GetType().Name);
            box.LastError = ex is MailboxException ? ex.Message : $"reading the mailbox failed ({ex.GetType().Name})";
            return new([], 0, box.LastError);
        }
    }
}
