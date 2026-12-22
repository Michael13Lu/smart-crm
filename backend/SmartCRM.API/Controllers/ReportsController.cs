using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Mapping;
using SmartCRM.Core.DTOs.Projects;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Controllers;

[ApiController]
[Route("api/reports")]
[Authorize]
public class ReportsController(AppDbContext db) : ControllerBase
{
    private string CurrentUserId =>
        User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)
        ?? throw new UnauthorizedAccessException();

    private static string MonthKey(DateTime d) => d.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    /// <summary>Income from the user's own orders for the last <paramref name="months"/> calendar months (this one included), per currency.</summary>
    [HttpGet("income")]
    public async Task<ActionResult<IncomeReportDto>> Income([FromQuery] int months = 12) =>
        Ok(await IncomeAsync(db, CurrentUserId, months));

    /// <summary>The income report of one user (also used by the MCP tool get_income_summary).</summary>
    internal static async Task<IncomeReportDto> IncomeAsync(AppDbContext db, string me, int months)
    {
        months = Math.Clamp(months, 1, 36);
        var now = DateTime.UtcNow;
        var thisMonth = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var from = thisMonth.AddMonths(-(months - 1));
        var keys = Enumerable.Range(0, months).Select(i => MonthKey(from.AddMonths(i))).ToList();

        var payments = await db.ProjectLogEntries.AsNoTracking()
            .Where(e => e.Project.OwnerId == me && e.Type == LogEntryType.Payment && e.Amount != null && e.Date >= from)
            .Select(e => new
            {
                e.Date, e.ProjectId, Title = e.Project.Title, Client = e.Project.Lead != null ? e.Project.Lead.Name : null,
                e.Project.Currency, Amount = e.Amount!.Value, e.Summary, e.Details,
            })
            .OrderByDescending(e => e.Date)
            .ToListAsync();

        var hours = await db.ProjectLogEntries.AsNoTracking()
            .Where(e => e.Project.OwnerId == me && e.Hours > 0 && e.Date >= from)
            .Select(e => new { e.Date, e.Hours, e.Project.Currency })
            .ToListAsync();

        var paidOrders = await db.Projects.AsNoTracking()
            .Where(p => p.OwnerId == me && p.PaidAt != null && p.PaidAt >= from)
            .Select(p => new { PaidAt = p.PaidAt!.Value, p.Currency })
            .ToListAsync();

        // Outstanding now: delivered orders not fully paid
        var delivered = await db.Projects.AsNoTracking()
            .Include(p => p.EstimateItems)
            .Where(p => p.OwnerId == me && p.Status == ProjectStatus.Delivered)
            .ToListAsync();
        var outstanding = delivered
            .Select(p => new { p.Currency, Due = Math.Max(0, ProjectMapper.Price(p) - (p.PaidAmount ?? 0)), Overdue = p.ExpectedPaymentAt < now })
            .Where(x => x.Due > 0)
            .GroupBy(x => x.Currency)
            .Select(g => new OutstandingDto(g.Key, g.Sum(x => x.Due), g.Count(),
                g.Where(x => x.Overdue).Sum(x => x.Due), g.Count(x => x.Overdue)))
            .OrderBy(o => o.Currency)
            .ToList();

        var currencies = payments.Select(p => p.Currency)
            .Concat(hours.Select(h => h.Currency))
            .Concat(outstanding.Select(o => o.Currency))
            .Distinct().OrderBy(c => c).ToList();

        var rows = (
            from cur in currencies
            from key in keys
            let pays = payments.Where(p => p.Currency == cur && MonthKey(p.Date) == key).ToList()
            select new MonthIncomeDto(
                Month: key,
                Currency: cur,
                Received: pays.Sum(p => p.Amount),
                Payments: pays.Count,
                Hours: hours.Where(h => h.Currency == cur && MonthKey(h.Date) == key).Sum(h => h.Hours),
                OrdersPaid: paidOrders.Count(o => o.Currency == cur && MonthKey(o.PaidAt) == key))
        ).ToList();

        return new IncomeReportDto(
            FromMonth: keys[0],
            ToMonth: keys[^1],
            Currencies: currencies,
            Months: rows,
            Outstanding: outstanding,
            Payments: payments.Select(p => new PaymentRowDto(p.Date, p.ProjectId, p.Title, p.Client, p.Currency, p.Amount, p.Summary, p.Details)).ToList());
    }
}
