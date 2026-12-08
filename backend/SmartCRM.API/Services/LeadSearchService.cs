using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Services;

public sealed record LeadSearchRunResult(int Fetched, int Matched, int Added, int Updated, int Notified);

/// <summary>
/// Client search: pulls open listings from the platforms (once for everyone) and from each user's own
/// job-alert mailbox, keeps the ones that match that user's settings, stores them as that user's JobLeads
/// and sends the user a Telegram alert for new listings that score high enough.
/// </summary>
public sealed class LeadSearchService(
    AppDbContext db, IEnumerable<IJobFeed> feeds, ITelegramClient telegram, JobMailService mail, ILogger<LeadSearchService> log)
{
    /// <summary>New and skipped listings older than this are removed, so the table stays small.</summary>
    public static readonly TimeSpan KeepFor = TimeSpan.FromDays(30);
    private const int MaxAlertsPerRun = 5;
    /// <summary>The longest description kept (the column's size); a longer one is cut and ends with "…".</summary>
    public const int MaxDescription = 4000;
    private static readonly SemaphoreSlim RunLock = new(1, 1);
    /// <summary>When each platform was last asked, so one with <see cref="IJobFeed.Every"/> is not asked too often.</summary>
    private static readonly Dictionary<string, DateTime> LastFetched = [];
    private static readonly string? AppUrl = Environment.GetEnvironmentVariable("FRONTEND_URL")?.TrimEnd('/');

    /// <summary>The user's settings; made with the defaults on the first visit.</summary>
    public async Task<LeadSearchSettings> GetSettingsAsync(string userId, CancellationToken ct = default)
    {
        var s = await db.LeadSearchSettings.FirstOrDefaultAsync(x => x.UserId == userId, ct);
        if (s is not null) return s;
        s = new LeadSearchSettings { UserId = userId };
        db.LeadSearchSettings.Add(s);
        await db.SaveChangesAsync(ct);
        return s;
    }

    /// <summary>
    /// One search pass for every user whose search is on (with <paramref name="force"/>: also when it is off),
    /// or only for <paramref name="userId"/>. Runs one at a time; a second call waits.
    /// </summary>
    public async Task<LeadSearchRunResult> RunAsync(DateTime nowUtc, bool force = false, CancellationToken ct = default,
        string? userId = null)
    {
        await RunLock.WaitAsync(ct);
        try
        {
            var query = db.LeadSearchSettings.Include(s => s.User).AsQueryable();
            if (userId is not null) query = query.Where(s => s.UserId == userId);
            var people = (await query.ToListAsync(ct)).Where(s => s.User!.IsActive && (force || s.Enabled)).ToList();
            if (people.Count == 0) return new(0, 0, 0, 0, 0);
            var plans = people.Select(s => (Settings: s, Criteria: LeadCriteria.From(s))).ToList();

            // The platforms are asked once, for everyone's skills together
            var skills = plans.SelectMany(p => p.Criteria.Skills).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var fromFeeds = new List<FeedProject>();
            var errors = new List<string>();
            foreach (var feed in feeds)
            {
                // A clock that went back (a run for another date) does not hold the platform back
                if (LastFetched.TryGetValue(feed.Source, out var last) && nowUtc >= last && nowUtc - last < feed.Every) continue;
                try
                {
                    fromFeeds.AddRange(await feed.FetchAsync(skills, ct));
                    LastFetched[feed.Source] = nowUtc;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    log.LogWarning("Client search: {Source} failed: {Error}", feed.Source, ex.Message);
                    errors.Add($"{feed.Source}: {ex.GetType().Name}");
                }
            }

            var total = new LeadSearchRunResult(0, 0, 0, 0, 0);
            foreach (var (settings, criteria) in plans)
            {
                var projects = new List<FeedProject>(fromFeeds);
                var userErrors = new List<string>(errors);
                // The user's own mailbox: job alerts from platforms that have no open API
                if (await mail.ReadAsync(settings.UserId, nowUtc, ct) is { } read)
                {
                    projects.AddRange(read.Projects);
                    if (read.Error is not null) userErrors.Add("Mail: " + read.Error);
                }

                var (matched, added, updated) = await StoreAsync(settings.UserId, criteria, projects, nowUtc, ct);
                await db.SaveChangesAsync(ct);

                var notified = settings.NotifyTelegram
                    ? await NotifyAsync(settings.User!, added.Where(l => l.Score >= settings.NotifyMinScore).ToList(), nowUtc, ct)
                    : 0;

                settings.LastRunAt = nowUtc;
                settings.LastRunSummary = $"{projects.Count} checked, {added.Count} new, {notified} sent to Telegram";
                settings.LastError = userErrors.Count > 0 ? Cut(string.Join("; ", userErrors), 500) : null;
                await db.SaveChangesAsync(ct);
                if (added.Count > 0) log.LogInformation("Client search for user {UserId}: {Summary}", settings.UserId, settings.LastRunSummary);

                total = new(total.Fetched + projects.Count, total.Matched + matched, total.Added + added.Count,
                    total.Updated + updated, total.Notified + notified);
            }

            await CheckFollowedAsync(people.Select(p => p.UserId).ToList(), nowUtc, ct);

            var cutoff = nowUtc - KeepFor;
            await db.JobLeads
                .Where(l => (l.Status == JobLeadStatus.New || l.Status == JobLeadStatus.Skipped) && l.ProjectId == null && l.FoundAt < cutoff)
                .ExecuteDeleteAsync(ct);
            return total;
        }
        finally { RunLock.Release(); }
    }

    /// <summary>Adds the user's new matching listings and refreshes the ones they already have. The caller saves.</summary>
    private async Task<(int Matched, List<JobLead> Added, int Updated)> StoreAsync(
        string userId, LeadCriteria criteria, List<FeedProject> projects, DateTime nowUtc, CancellationToken ct)
    {
        var matched = 0; var added = new List<JobLead>(); var updated = 0;
        foreach (var bySource in projects.GroupBy(p => p.Source))
        {
            var source = bySource.Key;
            var ids = bySource.Select(p => p.ExternalId).Distinct().ToList();
            var known = await db.JobLeads.Where(l => l.UserId == userId && l.Source == source && ids.Contains(l.ExternalId))
                .ToDictionaryAsync(l => l.ExternalId, ct);

            foreach (var p in bySource)
            {
                if (known.TryGetValue(p.ExternalId, out var lead))
                {
                    // Already listed: the numbers that change are refreshed and the listing is scored again,
                    // so "very few bids (3)" does not stay on a listing that now has 67.
                    var again = LeadScorer.Evaluate(p, criteria, nowUtc, rescoring: true);
                    var (score, reasons) = again.Keep
                        ? (again.Score, Cut(string.Join("; ", again.Reasons), 1000))
                        : (0, Cut("no longer fits: " + again.DropReason, 1000));
                    var budgetType = BudgetType(p);
                    if (lead.BidCount != p.BidCount || lead.AverageBid != p.AverageBid
                        || lead.Score != score || lead.ScoreReasons != reasons
                        || lead.BudgetType != budgetType || lead.BudgetMin != p.BudgetMin || lead.BudgetMax != p.BudgetMax
                        || lead.BudgetUsd != p.BudgetUsd)
                    {
                        lead.BidCount = p.BidCount;
                        lead.AverageBid = p.AverageBid;
                        // A pay read from the text later (a newer version of the reader) reaches listings already found
                        lead.BudgetType = budgetType;
                        lead.BudgetMin = p.BudgetMin;
                        lead.BudgetMax = p.BudgetMax;
                        lead.BudgetUsd = p.BudgetUsd;
                        lead.Currency = Cut(p.Currency.ToUpperInvariant(), 3)!;
                        lead.Score = score;
                        lead.ScoreReasons = reasons;
                        lead.UpdatedAt = nowUtc;
                        updated++;
                    }
                    continue;
                }

                var verdict = LeadScorer.Evaluate(p, criteria, nowUtc);
                if (!verdict.Keep) continue;
                matched++;
                lead = ToLead(userId, p, verdict, nowUtc);
                db.JobLeads.Add(lead);
                known[p.ExternalId] = lead; // the same job twice in one pass (two emails) is stored once
                added.Add(lead);
            }
        }
        return (matched, added, updated);
    }

    /// <summary>
    /// Listings the users follow (applied to, marked interesting or made an order from) are asked about again on
    /// platforms that allow it. One the platform took down or closed is marked; while its order still waits for
    /// the client (Found, Clarifying, Bid sent) the order gets a journal line and a new next action, and the user
    /// a Telegram message: a removed listing takes the bid with it, so the client will not answer.
    /// </summary>
    private async Task CheckFollowedAsync(List<string> userIds, DateTime nowUtc, CancellationToken ct)
    {
        var since = nowUtc - FollowFor;
        var followed = await db.JobLeads.Include(l => l.Project).Include(l => l.User)
            .Where(l => userIds.Contains(l.UserId)
                        && (l.ListingState == null || l.ListingState == ListingState.Open)
                        && (l.Status == JobLeadStatus.Applied || l.Status == JobLeadStatus.Interesting || l.ProjectId != null)
                        && l.FoundAt >= since)
            .ToListAsync(ct);
        if (followed.Count == 0) return;

        var changed = new List<JobLead>();
        foreach (var bySource in followed.GroupBy(l => l.Source))
        {
            var feed = feeds.FirstOrDefault(f => f.Source == bySource.Key);
            if (feed is null) continue;
            IReadOnlyDictionary<string, ListingState>? states;
            try { states = await feed.CheckAsync(bySource.Select(l => l.ExternalId).Distinct().ToList(), ct); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogWarning("Listing check: {Source} failed: {Error}", bySource.Key, ex.Message);
                continue;
            }
            if (states is null) continue;

            foreach (var lead in bySource)
            {
                if (!states.TryGetValue(lead.ExternalId, out var state)) continue;
                if (state == ListingState.Open)
                {
                    lead.ListingState ??= ListingState.Open;
                    continue;
                }
                lead.ListingState = state;
                lead.ListingChangedAt = nowUtc;
                lead.UpdatedAt = nowUtc;
                if (lead.Project is { Status: ProjectStatus.Found or ProjectStatus.Clarifying or ProjectStatus.BidSent } order)
                {
                    db.ProjectLogEntries.Add(new ProjectLogEntry
                    {
                        ProjectId = order.Id,
                        Type = LogEntryType.Note,
                        Date = nowUtc,
                        Summary = ListingNews(lead),
                        CreatedById = lead.UserId,
                    });
                    order.NextAction = state == ListingState.Removed
                        ? $"The listing is gone from {lead.Source}: mark the order Lost unless the client writes to you"
                        : $"The listing is closed on {lead.Source}: check there whether the client chose you";
                    order.UpdatedAt = nowUtc;
                    changed.Add(lead);
                }
            }
        }
        await db.SaveChangesAsync(ct);

        foreach (var byUser in changed.GroupBy(l => l.UserId))
            await NotifyListingNewsAsync(byUser.First().User!, byUser.ToList(), ct);
    }

    /// <summary>Listings followed this long after they were found are no longer asked about.</summary>
    public static readonly TimeSpan FollowFor = TimeSpan.FromDays(60);

    /// <summary>The journal line for a listing that stopped being open.</summary>
    public static string ListingNews(JobLead l) => l.ListingState == ListingState.Removed
        ? $"The listing was removed from {l.Source}; the bid is no longer visible to the client"
        : $"The listing was closed on {l.Source}: the client chose a freelancer or stopped taking bids";

    private async Task NotifyListingNewsAsync(ApplicationUser user, List<JobLead> leads, CancellationToken ct)
    {
        if (!telegram.IsConfigured || !user.IsActive || user.TelegramChatId is not { } chat) return;
        var sb = new StringBuilder();
        foreach (var l in leads)
        {
            sb.Append(l.ListingState == ListingState.Removed ? "⚠️ <b>Listing removed</b>\n" : "ℹ️ <b>Listing closed</b>\n");
            sb.Append("<b>").Append(E(l.Title)).Append("</b>\n").Append(E(ListingNews(l))).Append('\n');
            if (AppUrl is not null && l.ProjectId is { } id)
                sb.Append("<a href=\"").Append(E(AppUrl)).Append("/projects/").Append(id).Append("\">Open the order</a>\n");
            sb.Append('\n');
        }
        await telegram.SendMessageAsync(chat, sb.ToString().TrimEnd(), ct);
    }

    private static JobLead ToLead(string userId, FeedProject p, LeadVerdict v, DateTime now) => new()
    {
        UserId = userId,
        Source = p.Source,
        ExternalId = p.ExternalId,
        Url = Cut(p.Url, 1000)!,
        Title = Cut(p.Title.Trim(), 300)!,
        Description = Cut(p.Description.Trim(), MaxDescription),
        Skills = Cut(string.Join(", ", p.Skills), 1000),
        BudgetType = BudgetType(p),
        BudgetMin = p.BudgetMin,
        BudgetMax = p.BudgetMax,
        Currency = Cut(p.Currency.ToUpperInvariant(), 3)!,
        BudgetUsd = p.BudgetUsd,
        BidCount = p.BidCount,
        AverageBid = p.AverageBid,
        PostedAt = p.PostedAt,
        FoundAt = now,
        UpdatedAt = now,
        Score = v.Score,
        ScoreReasons = Cut(string.Join("; ", v.Reasons), 1000),
    };

    private static string BudgetType(FeedProject p) => p.BudgetType.ToLowerInvariant() switch
    {
        "hourly" => "hourly",
        "monthly" => "monthly",
        _ => "fixed",
    };

    /// <summary>Telegram alert to the user, if they are an active Admin/Manager with a linked chat. Returns listings sent.</summary>
    private async Task<int> NotifyAsync(ApplicationUser user, List<JobLead> leads, DateTime now, CancellationToken ct)
    {
        if (leads.Count == 0 || !telegram.IsConfigured || !user.IsActive || user.TelegramChatId is not { } chat) return 0;
        var manager = await db.UserRoles.Join(db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, r.Name })
            .AnyAsync(x => x.UserId == user.Id && (x.Name == "Admin" || x.Name == "Manager"), ct);
        if (!manager) return 0;

        var top = leads.OrderByDescending(l => l.Score).Take(MaxAlertsPerRun).ToList();
        if (!await telegram.SendMessageAsync(chat, BuildAlert(top, leads.Count, now), ct)) return 0;

        foreach (var l in top) l.NotifiedAt = now;
        await db.SaveChangesAsync(ct);
        return top.Count;
    }

    public static string BuildAlert(IReadOnlyList<JobLead> top, int total, DateTime now)
    {
        var sb = new StringBuilder();
        sb.Append(total == 1 ? "🔎 <b>New project</b>\n" : $"🔎 <b>{total} new projects</b>\n");
        foreach (var l in top)
        {
            sb.Append("\n<b>").Append(E(l.Title)).Append("</b>\n");
            sb.Append(E(l.Source)).Append(" · ").Append(Budget(l)).Append(" · ")
              .Append(l.BidCount switch { null => "bids not shown", 1 => "1 bid", var n => $"{n} bids" }).Append(" · ")
              .Append(Age(now - l.PostedAt)).Append('\n');
            sb.Append("⭐ ").Append(l.Score);
            if (!string.IsNullOrEmpty(l.ScoreReasons)) sb.Append(" — ").Append(E(l.ScoreReasons));
            sb.Append('\n');
            sb.Append("<a href=\"").Append(E(l.Url)).Append("\">Open listing</a>\n");
        }
        if (total > top.Count) sb.Append("\n…and ").Append(total - top.Count).Append(" more");
        if (AppUrl is not null) sb.Append("\n<a href=\"").Append(E(AppUrl)).Append("/find-work\">Open in Smart CRM</a>");
        return sb.ToString().TrimEnd();
    }

    public static string Budget(JobLead l)
    {
        static string N(decimal d) => d.ToString("#,0.##", CultureInfo.InvariantCulture);
        var range = (l.BudgetMin, l.BudgetMax) switch
        {
            ({ } a, { } b) when a != b => $"{N(a)}–{N(b)}",
            ({ } a, _) => N(a),
            (_, { } b) => N(b),
            _ => null,
        };
        if (range is null) return "budget not stated";
        var text = $"{range} {l.Currency}";
        if (l.BudgetType == "hourly") text += "/h";
        else if (l.BudgetType == "monthly") text += "/month";
        if (l.Currency != "USD" && l.BudgetUsd is { } usd) text += $" (~${N(Math.Round(usd))})";
        return text;
    }

    private static string Age(TimeSpan t) => t.TotalMinutes < 60
        ? $"{Math.Max(1, (int)t.TotalMinutes)} min ago"
        : t.TotalHours < 48 ? $"{(int)t.TotalHours} h ago" : $"{(int)t.TotalDays} days ago";

    private static string? Cut(string? s, int max) => s is null ? null : s.Length <= max ? s : s[..(max - 1)] + "…";
    private static string E(string s) => WebUtility.HtmlEncode(s);
}

/// <summary>While the server is awake, runs the client search every LEAD_SEARCH_INTERVAL_MINUTES (default 15).</summary>
public sealed class LeadSearchWorker(IServiceScopeFactory scopes, ILogger<LeadSearchWorker> log) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(
        int.TryParse(Environment.GetEnvironmentVariable("LEAD_SEARCH_INTERVAL_MINUTES"), out var m) ? Math.Clamp(m, 5, 240) : 15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken); // let startup and migrations finish
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<LeadSearchService>().RunAsync(DateTime.UtcNow, ct: stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogWarning(ex, "Client search run failed");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
