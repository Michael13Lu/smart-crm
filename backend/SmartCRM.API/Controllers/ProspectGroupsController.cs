using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Controllers;

public record ProspectGroupDto(
    Guid Id, string Name, bool IsActive, bool NeedsBooking, string? OfferHe, string? OfferRu, string? OfferEn,
    int SortOrder, int ProspectCount, int? TypicalValue);

public record SaveProspectGroupRequest(
    string Name, bool IsActive, bool NeedsBooking, string? OfferHe, string? OfferRu, string? OfferEn, int? SortOrder,
    int? TypicalValue = null);

/// <summary>
/// The user's own groups of businesses (clinics, garages, bakeries…): add, rename, set the offer text,
/// archive a group that is no longer relevant (its businesses stay), delete one (its businesses lose the group).
/// </summary>
[ApiController]
[Route("api/prospect-groups")]
[Authorize]
public class ProspectGroupsController(AppDbContext db) : ControllerBase
{
    /// <summary>All groups, active first, with how many businesses each holds.</summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<ProspectGroupDto>>> GetAll()
    {
        var groups = await db.ProspectGroups.AsNoTracking()
            .OrderByDescending(g => g.IsActive).ThenBy(g => g.SortOrder).ThenBy(g => g.Name)
            .Select(g => new ProspectGroupDto(g.Id, g.Name, g.IsActive, g.NeedsBooking, g.OfferHe, g.OfferRu, g.OfferEn,
                g.SortOrder, g.Prospects.Count, g.TypicalValue))
            .ToListAsync();
        return Ok(groups);
    }

    [HttpPost]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProspectGroupDto>> Create([FromBody] SaveProspectGroupRequest r)
    {
        if (await ValidateAsync(r, null) is { } error) return BadRequest(new { message = error });
        var g = new ProspectGroup
        {
            SortOrder = r.SortOrder ?? (await db.ProspectGroups.MaxAsync(x => (int?)x.SortOrder) ?? 0) + 1,
        };
        Apply(g, r);
        db.ProspectGroups.Add(g);
        await db.SaveChangesAsync();
        return Ok(ToDto(g, 0));
    }

    /// <summary>Rename, change the offers, archive (IsActive = false) or bring back.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProspectGroupDto>> Update(Guid id, [FromBody] SaveProspectGroupRequest r)
    {
        var g = await db.ProspectGroups.FirstOrDefaultAsync(x => x.Id == id);
        if (g is null) return NotFound();
        if (await ValidateAsync(r, id) is { } error) return BadRequest(new { message = error });
        Apply(g, r);
        if (r.SortOrder is { } order) g.SortOrder = order;
        await db.SaveChangesAsync();
        return Ok(ToDto(g, await db.Prospects.CountAsync(p => p.GroupId == id)));
    }

    /// <summary>Deletes the group. Its businesses stay, without a group.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var g = await db.ProspectGroups.FirstOrDefaultAsync(x => x.Id == id);
        if (g is null) return NotFound();
        await db.Prospects.Where(p => p.GroupId == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.GroupId, (Guid?)null));
        db.ProspectGroups.Remove(g);
        await db.SaveChangesAsync();
        return NoContent();
    }

    private async Task<string?> ValidateAsync(SaveProspectGroupRequest r, Guid? except)
    {
        var name = r.Name?.Trim() ?? "";
        if (name.Length == 0) return "Enter the group name.";
        if (name.Length > 100) return "The group name is too long (100 characters at most).";
        if ((r.OfferHe?.Length ?? 0) > 600 || (r.OfferRu?.Length ?? 0) > 600 || (r.OfferEn?.Length ?? 0) > 600)
            return "An offer text is too long (600 characters at most).";
        if (r.TypicalValue is < 0 or > 100) return "Typical value must be between 0 and 100.";
        var lower = name.ToLower();
        if (await db.ProspectGroups.AnyAsync(g => g.Id != except && g.Name.ToLower() == lower))
            return $"A group named \"{name}\" already exists.";
        return null;
    }

    private static void Apply(ProspectGroup g, SaveProspectGroupRequest r)
    {
        g.Name = r.Name.Trim();
        g.IsActive = r.IsActive;
        g.NeedsBooking = r.NeedsBooking;
        g.OfferHe = Clean(r.OfferHe);
        g.OfferRu = Clean(r.OfferRu);
        g.OfferEn = Clean(r.OfferEn);
        g.TypicalValue = r.TypicalValue;
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static ProspectGroupDto ToDto(ProspectGroup g, int count) =>
        new(g.Id, g.Name, g.IsActive, g.NeedsBooking, g.OfferHe, g.OfferRu, g.OfferEn, g.SortOrder, count, g.TypicalValue);
}
