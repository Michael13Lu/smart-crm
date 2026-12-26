using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Controllers;

public record ServiceOfferDto(
    Guid Id, string Name, string? Description, decimal? PriceFrom, decimal? PriceTo, string Currency, int? Days,
    List<ProspectFinding> Solves, bool IsActive, int SortOrder,
    string? Category, decimal? FirstPrice, decimal? MonthlyFrom, decimal? MonthlyTo, decimal? HourlyRate,
    decimal? HoursFrom, decimal? HoursTo, string? Extras, string? Terms, bool Approved);

public record SaveServiceOfferRequest(
    string? Name, string? Description, decimal? PriceFrom, decimal? PriceTo, string? Currency, int? Days,
    List<ProspectFinding>? Solves, bool IsActive = true, int? SortOrder = null,
    string? Category = null, decimal? FirstPrice = null, decimal? MonthlyFrom = null, decimal? MonthlyTo = null, decimal? HourlyRate = null,
    decimal? HoursFrom = null, decimal? HoursTo = null, string? Extras = null, string? Terms = null, bool Approved = false);

/// <param name="Field">Added, Deleted, or the changed field's name.</param>
public record PriceChangeDto(Guid Id, Guid OfferId, string OfferName, string Author, bool ByUser, string Field, string? OldValue, string? NewValue, DateTime CreatedAt);

/// <summary>
/// The price list: what the user sells, for how much and how much work it is. Meeting preparation offers the items that answer
/// what the site check found. Every change is written to the history. Only here a price is approved: assistants prepare drafts.
/// An item no longer sold is archived (IsActive = false) rather than deleted, so old meeting notes still make sense.
/// </summary>
[ApiController]
[Route("api/service-offers")]
[Authorize]
public class ServiceOffersController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IEnumerable<ServiceOfferDto>>> GetAll()
    {
        var list = await db.ServiceOffers.AsNoTracking()
            .OrderByDescending(o => o.IsActive).ThenBy(o => o.SortOrder).ThenBy(o => o.Name).ToListAsync();
        return Ok(list.Select(ToDto));
    }

    /// <summary>The latest changes, newest first; of one item when it is given.</summary>
    [HttpGet("history")]
    public async Task<List<PriceChangeDto>> History([FromQuery] Guid? offerId, CancellationToken ct) =>
        await db.PriceChanges.AsNoTracking().Where(c => offerId == null || c.OfferId == offerId)
            .OrderByDescending(c => c.CreatedAt).ThenBy(c => c.Field).Take(300)
            .Select(c => new PriceChangeDto(c.Id, c.OfferId, c.OfferName, c.AuthorName, c.ByUser, c.Field, c.OldValue, c.NewValue, c.CreatedAt))
            .ToListAsync(ct);

    [HttpPost]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ServiceOfferDto>> Create([FromBody] SaveServiceOfferRequest r)
    {
        var o = new ServiceOffer { SortOrder = r.SortOrder ?? (await db.ServiceOffers.MaxAsync(x => (int?)x.SortOrder) ?? 0) + 1 };
        Apply(o, r);
        if (PriceList.Check(o) is { } error) return BadRequest(new { message = error });
        db.ServiceOffers.Add(o);
        PriceList.Track(db, o, await Author(), byUser: true);
        await db.SaveChangesAsync();
        return Ok(ToDto(o));
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ServiceOfferDto>> Update(Guid id, [FromBody] SaveServiceOfferRequest r)
    {
        var o = await db.ServiceOffers.FirstOrDefaultAsync(x => x.Id == id);
        if (o is null) return NotFound();
        Apply(o, r);
        if (PriceList.Check(o) is { } error) return BadRequest(new { message = error });
        if (r.SortOrder is { } order) o.SortOrder = order;
        PriceList.Track(db, o, await Author(), byUser: true);
        await db.SaveChangesAsync();
        return Ok(ToDto(o));
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var o = await db.ServiceOffers.FirstOrDefaultAsync(x => x.Id == id);
        if (o is null) return NotFound();
        db.PriceChanges.Add(PriceList.Deleted(o, await Author()));
        db.ServiceOffers.Remove(o);
        await db.SaveChangesAsync();
        return NoContent();
    }

    private async Task<string> Author()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub);
        var name = await db.Users.Where(u => u.Id == id).Select(u => u.FullName).FirstOrDefaultAsync();
        return string.IsNullOrWhiteSpace(name) ? "User" : name.Length > 100 ? name[..100] : name;
    }

    private static void Apply(ServiceOffer o, SaveServiceOfferRequest r)
    {
        o.Name = r.Name ?? "";
        o.Category = r.Category;
        o.Description = r.Description;
        o.PriceFrom = r.PriceFrom;
        o.PriceTo = r.PriceTo;
        o.FirstPrice = r.FirstPrice;
        o.MonthlyFrom = r.MonthlyFrom;
        o.MonthlyTo = r.MonthlyTo;
        o.HourlyRate = r.HourlyRate;
        o.HoursFrom = r.HoursFrom;
        o.HoursTo = r.HoursTo;
        o.Currency = r.Currency is { Length: > 0 } c ? c : "ILS";
        o.Days = r.Days;
        o.Extras = r.Extras;
        o.Terms = r.Terms;
        o.Solves = string.Join(',', (r.Solves ?? []).Where(Enum.IsDefined).Distinct());
        o.IsActive = r.IsActive;
        o.Approved = r.Approved;
    }

    private static ServiceOfferDto ToDto(ServiceOffer o) => new(
        o.Id, o.Name, o.Description, o.PriceFrom, o.PriceTo, o.Currency, o.Days, MeetingPrep.Solves(o).ToList(), o.IsActive, o.SortOrder,
        o.Category, o.FirstPrice, o.MonthlyFrom, o.MonthlyTo, o.HourlyRate, o.HoursFrom, o.HoursTo, o.Extras, o.Terms, o.Approved);
}
