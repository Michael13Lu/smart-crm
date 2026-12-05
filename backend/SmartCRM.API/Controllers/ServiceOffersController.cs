using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Controllers;

public record ServiceOfferDto(
    Guid Id, string Name, string? Description, decimal? PriceFrom, decimal? PriceTo, string Currency, int? Days,
    List<ProspectFinding> Solves, bool IsActive, int SortOrder);

public record SaveServiceOfferRequest(
    string Name, string? Description, decimal? PriceFrom, decimal? PriceTo, string? Currency, int? Days,
    List<ProspectFinding>? Solves, bool IsActive = true, int? SortOrder = null);

/// <summary>
/// What the user sells, with price ranges. Meeting preparation offers the items that answer what the site check found.
/// An item no longer sold is archived (IsActive = false) rather than deleted, so old meeting notes still make sense.
/// </summary>
[ApiController]
[Route("api/service-offers")]
[Authorize]
public class ServiceOffersController(AppDbContext db) : ControllerBase
{
    private static readonly string[] Currencies = ["ILS", "USD", "EUR"];

    [HttpGet]
    public async Task<ActionResult<IEnumerable<ServiceOfferDto>>> GetAll()
    {
        var list = await db.ServiceOffers.AsNoTracking()
            .OrderByDescending(o => o.IsActive).ThenBy(o => o.SortOrder).ThenBy(o => o.Name).ToListAsync();
        return Ok(list.Select(ToDto));
    }

    [HttpPost]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ServiceOfferDto>> Create([FromBody] SaveServiceOfferRequest r)
    {
        if (Validate(r) is { } error) return BadRequest(new { message = error });
        var o = new ServiceOffer { SortOrder = r.SortOrder ?? (await db.ServiceOffers.MaxAsync(x => (int?)x.SortOrder) ?? 0) + 1 };
        Apply(o, r);
        db.ServiceOffers.Add(o);
        await db.SaveChangesAsync();
        return Ok(ToDto(o));
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ServiceOfferDto>> Update(Guid id, [FromBody] SaveServiceOfferRequest r)
    {
        var o = await db.ServiceOffers.FirstOrDefaultAsync(x => x.Id == id);
        if (o is null) return NotFound();
        if (Validate(r) is { } error) return BadRequest(new { message = error });
        Apply(o, r);
        if (r.SortOrder is { } order) o.SortOrder = order;
        await db.SaveChangesAsync();
        return Ok(ToDto(o));
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var deleted = await db.ServiceOffers.Where(x => x.Id == id).ExecuteDeleteAsync();
        return deleted == 0 ? NotFound() : NoContent();
    }

    private static string? Validate(SaveServiceOfferRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Name)) return "Enter a name.";
        if (r.PriceFrom is < 0 || r.PriceTo is < 0) return "Prices cannot be negative.";
        if (r.PriceFrom is { } a && r.PriceTo is { } b && b < a) return "“Price to” must not be lower than “price from”.";
        if (r.Days is < 0 or > 365) return "Days: from 0 to 365.";
        if (r.Currency is { Length: > 0 } c && !Currencies.Contains(c)) return "Currency: ILS, USD or EUR.";
        return null;
    }

    private static void Apply(ServiceOffer o, SaveServiceOfferRequest r)
    {
        o.Name = r.Name.Trim()[..Math.Min(r.Name.Trim().Length, 150)];
        var d = r.Description?.Trim();
        o.Description = string.IsNullOrEmpty(d) ? null : d[..Math.Min(d.Length, 1000)];
        o.PriceFrom = r.PriceFrom;
        o.PriceTo = r.PriceTo;
        o.Currency = r.Currency is { Length: > 0 } c ? c : "ILS";
        o.Days = r.Days;
        o.Solves = string.Join(',', (r.Solves ?? []).Where(Enum.IsDefined).Distinct());
        o.IsActive = r.IsActive;
    }

    private static ServiceOfferDto ToDto(ServiceOffer o) => new(
        o.Id, o.Name, o.Description, o.PriceFrom, o.PriceTo, o.Currency, o.Days, MeetingPrep.Solves(o).ToList(), o.IsActive, o.SortOrder);
}
