using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SmartCRM.API.Services;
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
        // Under the lock, so two adds of "Barbers" and "barbers" at once do not make two groups
        await using var tx = await LockGroupsAsync(db, HttpContext.RequestAborted);
        if (await ValidateAsync(r, null) is { } error) return BadRequest(new { message = error });
        var g = new ProspectGroup { SortOrder = r.SortOrder ?? await NextSortOrderAsync(db) };
        Apply(g, r);
        db.ProspectGroups.Add(g);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Ok(ToDto(g, 0));
    }

    /// <summary>Rename, change the offers, archive (IsActive = false) or bring back.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProspectGroupDto>> Update(Guid id, [FromBody] SaveProspectGroupRequest r)
    {
        await using var tx = await LockGroupsAsync(db, HttpContext.RequestAborted);
        var g = await db.ProspectGroups.FirstOrDefaultAsync(x => x.Id == id);
        if (g is null) return NotFound();
        if (await ValidateAsync(r, id) is { } error) return BadRequest(new { message = error });
        var typicalBefore = g.TypicalValue;
        Apply(g, r);
        if (r.SortOrder is { } order) g.SortOrder = order;
        await db.SaveChangesAsync();
        if (g.TypicalValue != typicalBefore)
            await ProspectPoints.RecalcAsync(db, await db.Prospects.Where(p => p.GroupId == id).Select(p => p.Id).ToListAsync());
        await tx.CommitAsync();
        return Ok(ToDto(g, await db.Prospects.CountAsync(p => p.GroupId == id)));
    }

    /// <summary>Deletes the group. Its businesses stay, without a group.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var g = await db.ProspectGroups.FirstOrDefaultAsync(x => x.Id == id);
        if (g is null) return NotFound();
        var businesses = await db.Prospects.Where(p => p.GroupId == id).Select(p => p.Id).ToListAsync();
        await db.Prospects.Where(p => p.GroupId == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.GroupId, (Guid?)null));
        db.ProspectGroups.Remove(g);
        await db.SaveChangesAsync();
        await ProspectPoints.RecalcAsync(db, businesses); // its characteristics went with it
        return NoContent();
    }

    private async Task<string?> ValidateAsync(SaveProspectGroupRequest r, Guid? except)
    {
        if (CheckFields(r) is { } error) return error;
        var name = r.Name.Trim();
        if (await SameNameAsync(db, name, except) is not null) return $"A group named \"{name}\" already exists.";
        return null;
    }

    public const int MaxName = 100;
    public const int MaxOffer = 600;

    /// <summary>The checks of a group's fields (not of its name being free), shared with the MCP tool add_group.</summary>
    internal static string? CheckFields(SaveProspectGroupRequest r)
    {
        var name = r.Name?.Trim() ?? "";
        if (name.Length == 0) return "Enter the group name.";
        if (name.Length > MaxName) return $"The group name is too long ({MaxName} characters at most).";
        if ((r.OfferHe?.Length ?? 0) > MaxOffer || (r.OfferRu?.Length ?? 0) > MaxOffer || (r.OfferEn?.Length ?? 0) > MaxOffer)
            return $"An offer text is too long ({MaxOffer} characters at most).";
        if (r.TypicalValue is < 0 or > 100) return "Typical value must be between 0 and 100.";
        return null;
    }

    /// <summary>The group with this name, case ignored (the database index alone tells "Barbers" from "barbers").</summary>
    internal static Task<ProspectGroup?> SameNameAsync(AppDbContext db, string name, Guid? except, CancellationToken ct = default)
    {
        var lower = name.Trim().ToLower();
        return db.ProspectGroups.FirstOrDefaultAsync(g => g.Id != except && g.Name.ToLower() == lower, ct);
    }

    internal static async Task<int> NextSortOrderAsync(AppDbContext db, CancellationToken ct = default) =>
        (await db.ProspectGroups.MaxAsync(x => (int?)x.SortOrder, ct) ?? 0) + 1;

    /// <summary>Adding or renaming groups runs one at a time, so a name is checked and taken in one step.</summary>
    internal static async Task<IDbContextTransaction> LockGroupsAsync(AppDbContext db, CancellationToken ct)
    {
        var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7340022)", ct);
        return tx;
    }

    internal static void Apply(ProspectGroup g, SaveProspectGroupRequest r)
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
