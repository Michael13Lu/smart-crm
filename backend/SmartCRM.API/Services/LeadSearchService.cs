using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Services;

public sealed record LeadSearchRunResult(int Fetched, int Matched, int Added, int Updated, int Notified);

/// <summary>
/// Client search: pulls open listings from the platforms, keeps the ones that match the settings,
/// stores them as JobLeads and sends a Telegram alert for new listings that score high enough.
/// </summary>
public sealed class LeadSearchService(
    AppDbContext db, IEnumerable<IJobFeed> feeds, ITelegramClient telegram, ILogger<LeadSearchService> log)
{
    /// <summary>New and skipped listings older than this are removed, so the table stays small.</summary>
    public static readonly TimeSpan KeepFor = TimeSpan.FromDays(30);
    private const int MaxAlertsPerRun = 5;
    private static readonly SemaphoreSlim RunLock = new(1, 1);
    /// <summary>When each platform was last asked, so one with <see cref="IJobFeed.Every"/> is not asked too often.</summary>
    private static readonly Dictionary<string, DateTime> LastFetched = [];
    private static readonly string? AppUrl = Environment.GetEnvironmentVariable("FRONTEND_URL")?.TrimEnd('/');

    public async Task<LeadSearchSettings> GetSettingsAsync(CancellationToken ct = default)
    {
        var s = await db.LeadSearchSettings.FirstOrDefaultAsync(x => x.Id == LeadSearchSettings.SingletonId, ct);
        if (s is not null) return s;
        s = new LeadSearchSettings();
        db.LeadSearchSettings.Add(s);
        await db.SaveChangesAsync(ct);
        return s;
    }

    /// <summary>One search pass over every platform. Runs one at a time; a second call waits.</summary>
    public async Task<LeadSearchRunResult> RunAsync(DateTime nowUtc, bool force = false, CancellationToken ct = default)
    {
        await RunLock.WaitAsync(ct);
        try
        {
            var settings = await GetSettingsAsync(ct);
            if (!settings.Enabled && !force) return new(0, 0, 0, 0, 0);
            var criteria = LeadCriteria.From(settings);

            var fetched = 0; var matched = 0; var added = new List<JobLead>(); var updated = 0;
            var errors = new List<string>();
            foreach (var feed in feeds)
            {
                // A clock that went back (a run for another date) does not hold the platform back
                if (LastFetched.TryGetValue(feed.Source, out var last) && nowUtc >= last && nowUtc - last < feed.Every) continue;
                IReadOnlyList<FeedProject> projects;
                try
                {
                    projects = await feed.FetchAsync(criteria.Skills, ct);
                    LastFetched[feed.Source] = nowUtc;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    log.LogWarning("Client search: {Source} failed: {Error}", feed.Source, ex.Message);
                    errors.Add($"{feed.Source}: {ex.GetType().Name}");
                    continue;
                }
                fetched += projects.Count;

                var ids = projects.Select(p => p.ExternalId).ToList();
                var known = await db.JobLeads.Where(l => l.Source == feed.Source && ids.Contains(l.ExternalId))
                    .ToDictionaryAsync(l => l.ExternalId, ct);

                foreach (var p in projects)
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
                    lead = ToLead(p, verdict, nowUtc);
                    db.JobLeads.Add(lead);
                    added.Add(lead);
                }
            }

            var cutoff = nowUtc - KeepFor;
            await db.JobLeads
                .Where(l => (l.Status == JobLeadStatus.New || l.Status == JobLeadStatus.Skipped) && l.ProjectId == null && l.FoundAt < cutoff)
                .ExecuteDeleteAsync(ct);

            await db.SaveChangesAsync(ct);

            var notified = settings.NotifyTelegram
                ? await NotifyAsync(added.Where(l => l.Score >= settings.NotifyMinScore).ToList(), nowUtc, ct)
                : 0;

            settings.LastRunAt = nowUtc;
            settings.LastRunSummary = $"{fetched} checked, {added.Count} new, {notified} sent to Telegram";
            settings.LastError = errors.Count > 0 ? string.Join("; ", errors) : null;
            await db.SaveChangesAsync(ct);

            if (added.Count > 0) log.LogInformation("Client search: {Summary}", settings.LastRunSummary);
            return new(fetched, matched, added.Count, updated, notified);
        }
        finally { RunLock.Release(); }
    }

    private static JobLead ToLead(FeedProject p, LeadVerdict v, DateTime now) => new()
    {
        Source = p.Source,
        ExternalId = p.ExternalId,
        Url = Cut(p.Url, 1000)!,
        Title = Cut(p.Title.Trim(), 300)!,
        Description = Cut(p.Description.Trim(), 4000),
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

    /// <summary>Telegram alert to every active Admin/Manager with a linked chat. Returns listings sent.</summary>
    private async Task<int> NotifyAsync(List<JobLead> leads, DateTime now, CancellationToken ct)
    {
        if (leads.Count == 0 || !telegram.IsConfigured) return 0;

        var managerIds = (await db.UserRoles.Join(db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, r.Name })
            .Where(x => x.Name == "Admin" || x.Name == "Manager").Select(x => x.UserId).ToListAsync(ct)).ToHashSet();
        var chats = (await db.Users.Where(u => u.IsActive && u.TelegramChatId != null).ToListAsync(ct))
            .Where(u => managerIds.Contains(u.Id)).Select(u => u.TelegramChatId!.Value).Distinct().ToList();
        if (chats.Count == 0) return 0;

        var top = leads.OrderByDescending(l => l.Score).Take(MaxAlertsPerRun).ToList();
        var message = BuildAlert(top, leads.Count, now);
        var delivered = false;
        foreach (var chat in chats)
            delivered |= await telegram.SendMessageAsync(chat, message, ct);
        if (!delivered) return 0;

        foreach (var l in top) l.NotifiedAt = now;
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
