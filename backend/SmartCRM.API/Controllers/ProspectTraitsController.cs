using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Controllers;

/// <param name="Applies">How many businesses have it.</param>
/// <param name="Checked">How many of them are checked (have a value).</param>
public record ProspectTraitDto(Guid Id, string Name, string Kind, List<string> Options, string Scope, Guid? GroupId, string? GroupName,
    Guid? ProspectId, string? ProspectName, int SortOrder, int Applies, int Checked,
    int Weight, List<string> PointsFor);

/// <param name="GroupId">Only for this group's businesses.</param>
/// <param name="ProspectId">Only for this one business.</param>
/// <param name="Weight">The points it gives to the need, 0–100 (null = as it is; a new one: none).</param>
/// <param name="PointsFor">The answers that give the points.</param>
public record SaveProspectTraitRequest(string Name, string Kind, List<string>? Options, Guid? GroupId, Guid? ProspectId, int? SortOrder,
    int? Weight = null, List<string>? PointsFor = null);

public record SetTraitValueRequest(string? Value);

/// <summary>
/// The user's own characteristics of businesses ("Parking", "Works on Saturday", "Staff"): define them for all businesses,
/// one group or one business, then mark for each business what it has. Shared by everyone, like the businesses.
/// </summary>
[ApiController]
[Route("api/prospect-traits")]
[Authorize]
public class ProspectTraitsController(AppDbContext db) : ControllerBase
{
    private string CurrentUserId =>
        User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)
        ?? throw new UnauthorizedAccessException();

    private BadRequestObjectResult Problem400(string message) => BadRequest(new { message });

    /// <summary>The characteristics for all businesses and for groups (one business's own come with the business), with how many are checked.</summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<ProspectTraitDto>>> GetAll(CancellationToken ct) =>
        Ok(await ListAsync(db, includeOwn: false, ct));

    internal static async Task<List<ProspectTraitDto>> ListAsync(AppDbContext db, bool includeOwn, CancellationToken ct)
    {
        var traits = await db.ProspectTraits.AsNoTracking().Include(t => t.Group).Include(t => t.Prospect)
            .Where(t => includeOwn || t.ProspectId == null)
            .OrderBy(t => t.GroupId != null).ThenBy(t => t.Group!.Name).ThenBy(t => t.SortOrder).ThenBy(t => t.Name).ToListAsync(ct);
        var total = await db.Prospects.CountAsync(ct);
        var byGroup = await db.Prospects.Where(p => p.GroupId != null).GroupBy(p => p.GroupId!.Value)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        // A value counts only while its business still has the characteristic (a business may have moved to another group)
        var ids = traits.Select(t => t.Id).ToList();
        var filled = await db.ProspectTraitValues.Where(v => ids.Contains(v.TraitId))
            .Where(v => v.Trait!.ProspectId != null ? v.ProspectId == v.Trait.ProspectId : v.Trait.GroupId == null || v.Prospect!.GroupId == v.Trait.GroupId)
            .GroupBy(v => v.TraitId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        return traits.Select(t => new ProspectTraitDto(
            t.Id, t.Name, ProspectTraitRules.KindName(t.Kind), t.Options, ProspectTraitRules.Scope(t), t.GroupId, t.Group?.Name,
            t.ProspectId, t.Prospect?.Name, t.SortOrder,
            t.ProspectId is not null ? 1 : t.GroupId is { } g ? byGroup.GetValueOrDefault(g) : total,
            filled.GetValueOrDefault(t.Id), t.Weight, t.PointsFor)).ToList();
    }

    [HttpPost]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProspectTraitDto>> Create([FromBody] SaveProspectTraitRequest r, CancellationToken ct)
    {
        var (trait, error) = await CreateAsync(db, r.Name, r.Kind, r.Options, r.GroupId, r.ProspectId, r.SortOrder, ct,
            weight: r.Weight ?? 0, pointsFor: r.PointsFor);
        if (error is not null) return Problem400(error);
        return Ok((await ListAsync(db, includeOwn: true, ct)).First(t => t.Id == trait!.Id));
    }

    /// <summary>Adds a characteristic under the lock. Returns the error, or the existing one when the name is taken in that scope.</summary>
    internal static async Task<(ProspectTrait? Trait, string? Error)> CreateAsync(AppDbContext db, string? name, string? kindName, List<string>? options,
        Guid? groupId, Guid? prospectId, int? sortOrder, CancellationToken ct, bool returnSame = false, int weight = 0, List<string>? pointsFor = null)
    {
        var kind = ProspectTraitRules.ParseKind(kindName);
        if (kind is null) return (null, $"The kind is one of: {string.Join(", ", ProspectTraitRules.KindNames)}.");
        if (ProspectTraitRules.CheckDefinition(name, kind.Value, options, out var clean) is { } bad) return (null, bad);
        if (ProspectPoints.Check(kind.Value, clean, weight, pointsFor, out var cleanPoints) is { } badPoints) return (null, badPoints);
        if (groupId is not null && prospectId is not null) return (null, "A characteristic is for a group or for one business, not both.");
        await using var tx = await ProspectTraitRules.LockAsync(db, ct);
        if (groupId is { } g && !await db.ProspectGroups.AnyAsync(x => x.Id == g, ct)) return (null, "No such group.");
        if (prospectId is { } p && !await db.Prospects.AnyAsync(x => x.Id == p, ct)) return (null, "No such business.");
        if (await db.ProspectTraits.CountAsync(ct) >= ProspectTraitRules.MaxTraits)
            return (null, $"There are already {ProspectTraitRules.MaxTraits} characteristics: remove ones you no longer use.");
        if (await ProspectTraitRules.SameNameAsync(db, name!, groupId, prospectId, null, ct) is { } same)
        {
            if (returnSame && same.GroupId == groupId && same.ProspectId == prospectId) return (same, null);
            return (null, $"There is already a characteristic “{same.Name}” ({Where(same)}) that the same businesses would have.");
        }
        var trait = new ProspectTrait
        {
            Name = name!.Trim(), Kind = kind.Value, Options = clean, GroupId = groupId, ProspectId = prospectId,
            Weight = weight, PointsFor = cleanPoints,
            SortOrder = sortOrder ?? (await db.ProspectTraits.MaxAsync(x => (int?)x.SortOrder, ct) ?? 0) + 1,
        };
        db.ProspectTraits.Add(trait);
        await db.SaveChangesAsync(ct);
        // More points are possible now: the need of its businesses that are already checked changes
        if (weight > 0) await ProspectPoints.RecalcAsync(db, await ProspectPoints.BusinessesOfAsync(db, trait, ct), ct);
        await tx.CommitAsync(ct);
        return (trait, null);
    }

    internal static string Where(ProspectTrait t) => t.ProspectId is not null ? $"only for {t.Prospect?.Name ?? "one business"}"
        : t.GroupId is not null ? $"for the group {t.Group?.Name}" : "for all businesses";

    /// <summary>Renames, changes the options, the points or the order. Who has it stays; the kind changes only while nothing is checked.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<ProspectTraitDto>> Update(Guid id, [FromBody] SaveProspectTraitRequest r, CancellationToken ct)
    {
        await using var tx = await ProspectTraitRules.LockAsync(db, ct);
        var t = await db.ProspectTraits.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (t is null) return NotFound();
        var kind = ProspectTraitRules.ParseKind(r.Kind);
        if (kind is null) return Problem400($"The kind is one of: {string.Join(", ", ProspectTraitRules.KindNames)}.");
        if (ProspectTraitRules.CheckDefinition(r.Name, kind.Value, r.Options, out var clean) is { } bad) return Problem400(bad);
        if (r.GroupId != t.GroupId || r.ProspectId != t.ProspectId)
            return Problem400("Who has a characteristic cannot change: add a new one instead.");
        var values = await db.ProspectTraitValues.Where(v => v.TraitId == id).ToListAsync(ct);
        if (kind != t.Kind && values.Count > 0)
            return Problem400($"{values.Count} businesses are checked for it: its kind can change only while none is.");
        var dropped = t.Kind == TraitKind.Choice && kind == TraitKind.Choice
            ? values.Count(v => !clean.Contains(v.Value, StringComparer.OrdinalIgnoreCase)) : 0;
        if (dropped > 0) return Problem400($"{dropped} businesses have an option you removed: change them first.");
        if (await ProspectTraitRules.SameNameAsync(db, r.Name, t.GroupId, t.ProspectId, t.Id, ct) is { } same)
            return Problem400($"There is already a characteristic “{same.Name}” ({Where(same)}) that the same businesses would have.");

        var weight = r.Weight ?? t.Weight;
        if (ProspectPoints.Check(kind.Value, clean, weight, r.PointsFor ?? t.PointsFor, out var pointsFor) is { } badPoints) return Problem400(badPoints);
        var pointsChanged = weight != t.Weight || !pointsFor.SequenceEqual(t.PointsFor);

        // An option renamed only in case keeps its businesses
        if (kind == TraitKind.Choice)
            foreach (var v in values) v.Value = clean.First(o => string.Equals(o, v.Value, StringComparison.OrdinalIgnoreCase));
        t.Name = r.Name.Trim();
        t.Kind = kind.Value;
        t.Options = clean;
        t.Weight = weight;
        t.PointsFor = pointsFor;
        if (r.SortOrder is { } order) t.SortOrder = order;
        await db.SaveChangesAsync(ct);
        if (pointsChanged) await ProspectPoints.RecalcAsync(db, await ProspectPoints.BusinessesOfAsync(db, t, ct), ct);
        await tx.CommitAsync(ct);
        return Ok((await ListAsync(db, includeOwn: true, ct)).First(x => x.Id == id));
    }

    /// <summary>Deletes a characteristic and what every business had for it.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await using var tx = await ProspectTraitRules.LockAsync(db, ct);
        var t = await db.ProspectTraits.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (t is null) return NotFound();
        var businesses = t.Weight > 0 ? await ProspectPoints.BusinessesOfAsync(db, t, ct) : [];
        await db.ProspectTraits.Where(x => x.Id == id).ExecuteDeleteAsync(ct);
        await ProspectPoints.RecalcAsync(db, businesses, ct);
        await tx.CommitAsync(ct);
        return NoContent();
    }

    /// <summary>One business's characteristics with what it has (null = not checked).</summary>
    [HttpGet("~/api/prospects/{prospectId:guid}/traits")]
    public async Task<ActionResult<IEnumerable<BusinessTraitDto>>> ForBusiness(Guid prospectId, CancellationToken ct)
    {
        var p = await db.Prospects.AsNoTracking().Where(x => x.Id == prospectId).Select(x => new { x.GroupId }).FirstOrDefaultAsync(ct);
        if (p is null) return NotFound();
        return Ok(await ProspectTraitRules.ForBusinessAsync(db, prospectId, p.GroupId, ct));
    }

    /// <summary>Marks what the business has for one characteristic; an empty value makes it "not checked" again.</summary>
    [HttpPut("~/api/prospects/{prospectId:guid}/traits/{traitId:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<IEnumerable<BusinessTraitDto>>> SetValue(Guid prospectId, Guid traitId, [FromBody] SetTraitValueRequest r, CancellationToken ct)
    {
        var p = await db.Prospects.Where(x => x.Id == prospectId).FirstOrDefaultAsync(ct);
        if (p is null) return NotFound();
        var t = await ProspectTraitRules.For(db.ProspectTraits.AsNoTracking(), prospectId, p.GroupId).FirstOrDefaultAsync(x => x.Id == traitId, ct);
        if (t is null) return Problem400("This business does not have that characteristic.");
        var (value, error) = ProspectTraitRules.Normalize(t, r.Value);
        if (error is not null) return Problem400(error);
        var by = (await db.Users.AsNoTracking().Where(u => u.Id == CurrentUserId).Select(u => u.FullName).FirstOrDefaultAsync(ct))?.Trim() ?? "";
        try
        {
            if (await ProspectTraitRules.SetAsync(db, prospectId, traitId, value, by, ct))
            {
                p.UpdatedAt = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
            }
        }
        catch (DbUpdateException)
        {
            // Two saves at once: the other one won; write ours over it
            db.ChangeTracker.Clear();
            await ProspectTraitRules.SetAsync(db, prospectId, traitId, value, by, ct);
            await db.SaveChangesAsync(ct);
        }
        if (t.Weight > 0) await ProspectPoints.RecalcAsync(db, [prospectId], ct);
        return Ok(await ProspectTraitRules.ForBusinessAsync(db, prospectId, p.GroupId, ct));
    }
}
