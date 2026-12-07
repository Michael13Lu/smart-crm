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

        var inbox = client.Inbox;
        await inbox.OpenAsync(FolderAccess.ReadOnly, ct);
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
}

/// <summary>
/// Turns a platform's job-alert email into listings: every link to a job page becomes one listing,
/// titled by the link's text, with the text up to the next job link as its description.
/// Emails without job links (account notices, newsletters) give nothing.
/// </summary>
public static class JobMailParser
{
    private sealed record Platform(string Domain, string Source, Regex JobLink);

    private const RegexOptions Opts = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static readonly Platform[] Platforms =
    [
        new("guru.com", "Guru", new(@"^https?://(?:www\.)?guru\.com/(?:work/detail|jobs?/details?|d/jobs/id)/[^\s?#]+", Opts)),
        new("peopleperhour.com", "PeoplePerHour", new(@"^https?://(?:www\.)?peopleperhour\.com/freelance-jobs/[^\s?#]+", Opts)),
        new("upwork.com", "Upwork", new(@"^https?://(?:www\.)?upwork\.com/(?:jobs|freelance-jobs/apply)/[^\s?#]+", Opts)),
    ];

    /// <summary>Link texts that say nothing about the job.</summary>
    private static readonly HashSet<string> Generic = new(StringComparer.OrdinalIgnoreCase)
    {
        "view job", "view the job", "view project", "view details", "details", "apply", "apply now", "bid now", "bid",
        "send proposal", "submit a proposal", "see more", "more", "learn more", "view", "open", "here", "click here",
        "view all jobs", "see all jobs", "read more",
    };

    private static readonly Regex Anchor = new(@"<a\b[^>]*?href\s*=\s*[""'](?<href>[^""']+)[""'][^>]*>(?<text>.*?)</a>",
        Opts | RegexOptions.Singleline);
    private static readonly Regex PlainUrl = new(@"https?://[^\s<>""')\]]+", Opts);
    private static readonly Regex Tags = new(@"<(?:style|script)\b.*?</(?:style|script)>|<[^>]+>", Opts | RegexOptions.Singleline);
    private static readonly Regex Spaces = new(@"\s+");
    private static readonly Regex Fixed = new(
        @"(?<cur>US\$|\$|USD|€|EUR|£|GBP)\s?(?<a>\d{1,3}(?:,\d{3})+|\d+(?:\.\d+)?)(?:\s?(?:-|–|to)\s?(?:US\$|\$|USD|€|EUR|£|GBP)?\s?(?<b>\d{1,3}(?:,\d{3})+|\d+(?:\.\d+)?))?",
        Opts);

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
        string body;
        if (!string.IsNullOrWhiteSpace(mail.Html))
        {
            body = mail.Html;
            foreach (Match m in Anchor.Matches(body))
            {
                var url = Clean(WebUtility.HtmlDecode(m.Groups["href"].Value));
                if (url is null || !platform.JobLink.IsMatch(url)) continue;
                links.Add((m.Index, m.Index + m.Length, url, Text(m.Groups["text"].Value)));
            }
        }
        else
        {
            body = mail.Text ?? "";
            foreach (Match m in PlainUrl.Matches(body))
            {
                var url = Clean(m.Value);
                if (url is null || !platform.JobLink.IsMatch(url)) continue;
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
            var title = g.Select(l => l.Title).Where(t => t.Length >= 6 && !Generic.Contains(t))
                            .OrderByDescending(t => t.Length).FirstOrDefault()
                        ?? FromSlug(url);
            var next = starts.FirstOrDefault(s => s > first.At);
            var block = Text(body[first.End..(next > first.End ? next : body.Length)]);
            if (block.StartsWith(title, StringComparison.OrdinalIgnoreCase)) block = block[title.Length..].TrimStart(' ', '-', '–', '·', '|');
            if (block.Length > 1500) block = block[..1499] + "…";
            result.Add(Listing(platform.Source, url, title, block, mail.Date));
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
            var a = Number(m.Groups["a"].Value); var b = m.Groups["b"].Success ? Number(m.Groups["b"].Value) : null;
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

    /// <summary>The link without its tracking query; null for anything that is not http(s).</summary>
    private static string? Clean(string href)
    {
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
            var fetch = await reader.FetchAsync(box.Address, password, box.LastUid, box.UidValidity, nowUtc - FirstLookBack, ct);
            var projects = fetch.Items.SelectMany(JobMailParser.Parse).ToList();
            box.UidValidity = fetch.UidValidity;
            box.LastUid = fetch.LastUid ?? box.LastUid;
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
