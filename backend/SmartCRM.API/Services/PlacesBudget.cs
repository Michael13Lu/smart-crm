using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Services;

/// <summary>Requests in one calendar month (UTC), "2026-12".</summary>
public record PlacesMonthDto(string Month, int Requests);

/// <summary>
/// What the Google search has used, against the CRM's limits and Google's free allowance.
/// EstimatedCostUsd: what the month would cost above the free allowance (0 while the limits hold).
/// </summary>
public record PlacesStatusDto(
    bool Configured, int Today, int DailyLimit, int Month, int MonthlyLimit,
    int FreePerMonth, decimal PricePer1000Usd, decimal EstimatedCostUsd, DateOnly? TrialEndsOn,
    List<PlacesMonthDto> History, List<string> Warnings);

/// <summary>Counting Google requests, the limits from Settings, and the reminders for the morning digest.</summary>
public sealed class PlacesBudget(AppDbContext db)
{
    /// <summary>Reminders start this many days before the Free Trial ends.</summary>
    public const int TrialWarningDays = 14;
    /// <summary>A month this full (percent of the monthly limit) gets a reminder.</summary>
    public const int MonthWarningPercent = 80;

    public async Task<PlacesSettings> SettingsAsync(CancellationToken ct = default) =>
        await db.PlacesSettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new PlacesSettings();

    public async Task<PlacesStatusDto> StatusAsync(bool configured, CancellationToken ct = default)
    {
        var s = await SettingsAsync(ct);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var since = monthStart.AddMonths(-5);
        var rows = await db.PlacesUsage.AsNoTracking().Where(u => u.Day >= since).ToListAsync(ct);
        var month = rows.Where(u => u.Day >= monthStart).Sum(u => u.Requests);
        var history = Enumerable.Range(0, 6).Select(i => monthStart.AddMonths(-i))
            .Select(m => new PlacesMonthDto(m.ToString("yyyy-MM", CultureInfo.InvariantCulture),
                rows.Where(u => u.Day.Year == m.Year && u.Day.Month == m.Month).Sum(u => u.Requests)))
            .ToList();
        return new PlacesStatusDto(
            configured, rows.FirstOrDefault(u => u.Day == today)?.Requests ?? 0, s.DailyLimit, month, s.MonthlyLimit,
            PlacesSettings.GoogleFreePerMonth, PlacesSettings.PricePer1000Usd, Cost(month), s.TrialEndsOn,
            history, Reminders(s, month, today));
    }

    /// <summary>Google's price for a month's requests above its free allowance (first tier), in USD.</summary>
    public static decimal Cost(int monthRequests) =>
        Math.Round(Math.Max(0, monthRequests - PlacesSettings.GoogleFreePerMonth) * PlacesSettings.PricePer1000Usd / 1000m, 2);

    /// <summary>What to remind about: the month filling up, the Free Trial ending soon or just ended.</summary>
    public static List<string> Reminders(PlacesSettings s, int monthRequests, DateOnly today)
    {
        var list = new List<string>();
        if (s.MonthlyLimit > 0 && monthRequests * 100 >= s.MonthlyLimit * MonthWarningPercent)
            list.Add(monthRequests >= s.MonthlyLimit
                ? $"Google search: this month's limit of {s.MonthlyLimit} requests is used up; it works again on the 1st."
                : $"Google search: {monthRequests} of {s.MonthlyLimit} requests used this month.");
        if (s.TrialEndsOn is { } end)
        {
            var days = end.DayNumber - today.DayNumber;
            var date = end.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
            if (days is >= 0 and <= TrialWarningDays)
                list.Add(days == 0
                    ? $"Google Free Trial ends today ({date}): the search stops unless you activate the full account."
                    : $"Google Free Trial ends in {days} {(days == 1 ? "day" : "days")} ({date}): then the search stops unless you activate the full account.");
            else if (days is < 0 and >= -7)
                list.Add($"Google Free Trial ended on {date}: the search is stopped until you activate the full account (then update the date in Settings).");
        }
        return list;
    }

    /// <summary>Counts one request for today, before Google is called.</summary>
    public Task CountAsync(CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "PlacesUsage" ("Day", "Requests") VALUES ({today}, 1)
            ON CONFLICT ("Day") DO UPDATE SET "Requests" = "PlacesUsage"."Requests" + 1
            """, ct);
    }

    public async Task SaveAsync(int dailyLimit, int monthlyLimit, DateOnly? trialEndsOn, CancellationToken ct = default)
    {
        var s = await db.PlacesSettings.FirstOrDefaultAsync(ct);
        if (s is null)
        {
            s = new PlacesSettings();
            db.PlacesSettings.Add(s);
        }
        s.DailyLimit = dailyLimit;
        s.MonthlyLimit = monthlyLimit;
        s.TrialEndsOn = trialEndsOn;
        s.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }
}
