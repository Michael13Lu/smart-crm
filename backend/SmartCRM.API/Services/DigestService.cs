using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SmartCRM.Core.DTOs.Projects;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Services;

/// <summary>
/// The Telegram morning digest: what is overdue, what is due today, who owes money.
/// Sent once per local day to every active Admin/Manager who linked Telegram, at DIGEST_HOUR (default 8)
/// in DIGEST_TIMEZONE (default Asia/Jerusalem). Nothing is sent on a day with nothing to say.
/// </summary>
public sealed class DigestService(AppDbContext db, ITelegramClient telegram, ILogger<DigestService> log)
{
    public static readonly TimeZoneInfo Zone = FindZone(Environment.GetEnvironmentVariable("DIGEST_TIMEZONE") ?? "Asia/Jerusalem");
    public static readonly int Hour = int.TryParse(Environment.GetEnvironmentVariable("DIGEST_HOUR"), out var h) ? Math.Clamp(h, 0, 23) : 8;
    private static readonly string? AppUrl = Environment.GetEnvironmentVariable("FRONTEND_URL")?.TrimEnd('/');

    private static TimeZoneInfo FindZone(string id)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch { return TimeZoneInfo.Utc; }
    }

    /// <summary>Sends today's digest to everyone who is due one. Returns how many were sent.</summary>
    public async Task<int> SendDueAsync(DateTime nowUtc, CancellationToken ct = default)
    {
        if (!telegram.IsConfigured) return 0;
        var local = TimeZoneInfo.ConvertTimeFromUtc(nowUtc, Zone);
        if (local.Hour < Hour) return 0;
        var today = DateOnly.FromDateTime(local);

        var managerIds = (await db.UserRoles.Join(db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, r.Name })
            .Where(x => x.Name == "Admin" || x.Name == "Manager").Select(x => x.UserId).ToListAsync(ct)).ToHashSet();
        var users = await db.Users
            .Where(u => u.IsActive && u.TelegramChatId != null && (u.TelegramDigestSentOn == null || u.TelegramDigestSentOn < today))
            .ToListAsync(ct);
        users = users.Where(u => managerIds.Contains(u.Id)).ToList();
        if (users.Count == 0) return 0;

        var sent = 0;
        foreach (var user in users)
        {
            // Each user's own orders: the digest is built for them
            var message = await BuildAsync(user.Id, nowUtc, ct);
            // An empty day is marked as done too, so the check does not repeat all day.
            if (message is null || await telegram.SendMessageAsync(user.TelegramChatId!.Value, message, ct))
            {
                user.TelegramDigestSentOn = today;
                if (message is not null) sent++;
            }
        }
        await db.SaveChangesAsync(ct);
        if (sent > 0) log.LogInformation("Telegram digest sent to {Count} user(s)", sent);
        return sent;
    }

    /// <summary>The user's digest text (Telegram HTML): their own orders and the shared outreach; null when there is nothing to report.</summary>
    public async Task<string?> BuildAsync(string userId, DateTime nowUtc, CancellationToken ct = default)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(nowUtc, Zone);
        var endOfDayUtc = TimeZoneInfo.ConvertTimeToUtc(local.Date.AddDays(1), Zone);
        var agenda = await AgendaBuilder.BuildAsync(db, userId, nowUtc, endOfDayUtc);

        var overdue = agenda.Overdue.ToList();
        var today = agenda.Today.ToList();
        var unpaid = agenda.AwaitingPayment.ToList();
        var replies = agenda.AwaitingReply.Count();
        // Outreach: businesses whose follow-up falls today or earlier
        var followUps = await db.Prospects.AsNoTracking()
            .Where(p => p.NextContactAt != null && p.NextContactAt < endOfDayUtc && !p.DoNotContact
                        && p.Status != SmartCRM.Core.Entities.ProspectStatus.Won && p.Status != SmartCRM.Core.Entities.ProspectStatus.Lost)
            .OrderBy(p => p.NextContactAt).Select(p => p.Name).ToListAsync(ct);
        // Meetings with businesses: today's, and past ones nobody has summed up yet
        var meetings = await db.ProspectMeetings.AsNoTracking()
            .Where(m => m.State == SmartCRM.Core.Entities.MeetingState.Scheduled && m.StartsAt < endOfDayUtc)
            .OrderBy(m => m.StartsAt).Select(m => new { m.StartsAt, Name = m.Prospect!.Name, m.Location }).ToListAsync(ct);
        // Google search: the month filling up, the Free Trial ending — easy to forget, costly to miss
        var places = await PlacesRemindersAsync(nowUtc, DateOnly.FromDateTime(local), ct);
        if (overdue.Count + today.Count + unpaid.Count + followUps.Count + meetings.Count + places.Count == 0) return null;

        var sb = new StringBuilder();
        sb.Append("<b>Smart CRM · ").Append(E(local.ToString("dddd d MMM", CultureInfo.InvariantCulture))).Append("</b>\n");
        Section(sb, "⚠️ Overdue", overdue, local);
        Section(sb, "📌 Today", today, local);
        if (unpaid.Count > 0)
        {
            sb.Append("\n<b>💰 Waiting for payment</b>\n");
            foreach (var p in unpaid.Take(8))
            {
                var due = Math.Max(0, (p.AgreedPrice ?? 0) - (p.PaidAmount ?? 0));
                sb.Append("• ").Append(E(p.Title));
                if (due > 0) sb.Append(" — ").Append(due.ToString("#,0.##", CultureInfo.InvariantCulture)).Append(' ').Append(E(p.Currency));
                sb.Append('\n');
            }
            if (unpaid.Count > 8) sb.Append("…and ").Append(unpaid.Count - 8).Append(" more\n");
        }
        if (replies > 0) sb.Append("\n💬 Waiting for a client reply: ").Append(replies).Append('\n');
        if (meetings.Count > 0)
        {
            sb.Append("\n<b>🤝 Meetings (").Append(meetings.Count).Append(")</b>\n");
            foreach (var m in meetings.Take(8))
            {
                var at = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(m.StartsAt, DateTimeKind.Utc), Zone);
                sb.Append("• ");
                if (m.StartsAt < nowUtc) sb.Append("<i>sum up:</i> ").Append(E(m.Name)).Append(" (").Append(at.ToString("d MMM HH:mm", CultureInfo.InvariantCulture)).Append(')');
                else sb.Append(at.ToString("HH:mm", CultureInfo.InvariantCulture)).Append(' ').Append(E(m.Name));
                if (!string.IsNullOrEmpty(m.Location) && m.StartsAt >= nowUtc) sb.Append(" — ").Append(E(m.Location));
                sb.Append('\n');
            }
            if (meetings.Count > 8) sb.Append("…and ").Append(meetings.Count - 8).Append(" more\n");
        }
        if (followUps.Count > 0)
        {
            sb.Append("\n<b>📞 Follow up with businesses (").Append(followUps.Count).Append(")</b>\n");
            foreach (var name in followUps.Take(8)) sb.Append("• ").Append(E(name)).Append('\n');
            if (followUps.Count > 8) sb.Append("…and ").Append(followUps.Count - 8).Append(" more\n");
            if (AppUrl is not null) sb.Append("<a href=\"").Append(E(AppUrl)).Append("/prospects\">Open Prospects</a>\n");
        }
        if (places.Count > 0)
        {
            sb.Append("\n<b>🔎 Google search</b>\n");
            foreach (var line in places) sb.Append("• ").Append(E(line)).Append('\n');
            if (AppUrl is not null) sb.Append("<a href=\"").Append(E(AppUrl)).Append("/settings\">Open Settings</a>\n");
        }
        if (AppUrl is not null) sb.Append("\n<a href=\"").Append(E(AppUrl)).Append("/today\">Open Today</a>");
        return sb.ToString();
    }

    private async Task<List<string>> PlacesRemindersAsync(DateTime nowUtc, DateOnly localToday, CancellationToken ct)
    {
        var settings = await db.PlacesSettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new SmartCRM.Core.Entities.PlacesSettings();
        var utcToday = DateOnly.FromDateTime(nowUtc);
        var monthStart = new DateOnly(utcToday.Year, utcToday.Month, 1);
        var month = await db.PlacesUsage.AsNoTracking().Where(u => u.Day >= monthStart).SumAsync(u => u.Requests, ct);
        return PlacesBudget.Reminders(settings, month, localToday);
    }

    private static void Section(StringBuilder sb, string title, List<AgendaItemDto> items, DateTime local)
    {
        if (items.Count == 0) return;
        sb.Append("\n<b>").Append(title).Append(" (").Append(items.Count).Append(")</b>\n");
        foreach (var i in items.Take(10))
        {
            sb.Append("• ").Append(E(i.Title));
            if (!string.IsNullOrEmpty(i.Subtitle)) sb.Append(" — ").Append(E(i.Subtitle));
            if (i.Date is { } d && i.IsOverdue)
            {
                var days = (local.Date - TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(d, DateTimeKind.Utc), Zone).Date).Days;
                if (days > 0) sb.Append(" <i>(").Append(days).Append(days == 1 ? " day" : " days").Append(")</i>");
            }
            sb.Append('\n');
        }
        if (items.Count > 10) sb.Append("…and ").Append(items.Count - 10).Append(" more\n");
    }

    private static string E(string s) => WebUtility.HtmlEncode(s);
}

/// <summary>While the server is awake, checks every few minutes whether the morning digest is due.</summary>
public sealed class DigestWorker(IServiceScopeFactory scopes, ILogger<DigestWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken); // let startup and migrations finish
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<DigestService>().SendDueAsync(DateTime.UtcNow, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogWarning(ex, "Telegram digest check failed");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
