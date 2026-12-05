using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Controllers;

/// <param name="Country">Empty = Israel. Other countries are added to the query and lean the results to that country.</param>
public record PlaceSearchRequest(string? Type, string? City, string? Language, string? PageToken, string? Country = null);
public record SavePlacesSettingsRequest(int DailyLimit, int MonthlyLimit, DateOnly? TrialEndsOn);

/// <summary>New: not in the list. InList: this very place is linked to a business. MaybeInList: a business with a similar
/// name/address is in the list (link it if it is the same). DoNotContact: it, or its look-alike, asked not to be contacted.</summary>
public enum PlaceState { New, InList, MaybeInList, DoNotContact }

public record PlaceResultDto(
    string PlaceId, string Name, string? Address, string? PrimaryType, string? MapsUrl, string? BusinessStatus,
    PlaceState State, Guid? ProspectId, string? ProspectName, string? Reason);

public record PlaceSearchDto(List<PlaceResultDto> Results, string? NextPageToken, PlacesStatusDto Usage);
public record LinkPlaceRequest(Guid ProspectId, string? PlaceId);

/// <summary>
/// Search Google for businesses of a kind in a city, and see which are new to the list.
/// Google's terms: results are shown and dropped — only a place ID is ever stored (on "Add" or "Link").
/// Every request counts against the CRM's own daily and monthly limits, which sit under Google's free allowance.
/// </summary>
[ApiController]
[Route("api/places")]
[Authorize(Roles = "Admin,Manager")]
public partial class PlacesController(AppDbContext db, IPlacesClient places, PlacesBudget budget) : ControllerBase
{
    [GeneratedRegex(@"^[A-Za-z0-9_\-]{10,300}$")]
    private static partial Regex PlaceIdPattern();

    public static bool IsPlaceId(string? s) => s is not null && PlaceIdPattern().IsMatch(s);

    private static readonly string[] Languages = ["he", "en", "ru"];

    /// <summary>What was used today and this month, against the limits and Google's free allowance; history; reminders.</summary>
    [HttpGet("status")]
    public async Task<ActionResult<PlacesStatusDto>> Status() => Ok(await UsageAsync());

    /// <summary>The limits (never above Google's free allowance) and the Free Trial end date for reminders.</summary>
    [HttpPut("settings")]
    public async Task<ActionResult<PlacesStatusDto>> SaveSettings([FromBody] SavePlacesSettingsRequest r)
    {
        if (r.MonthlyLimit is < 0 or > PlacesSettings.GoogleFreePerMonth)
            return BadRequest(new { message = $"The monthly limit must be between 0 and {PlacesSettings.GoogleFreePerMonth} (Google's free allowance)." });
        if (r.DailyLimit < 0 || r.DailyLimit > r.MonthlyLimit)
            return BadRequest(new { message = "The daily limit must be between 0 and the monthly limit." });
        await budget.SaveAsync(r.DailyLimit, r.MonthlyLimit, r.TrialEndsOn);
        return Ok(await UsageAsync());
    }

    [HttpPost("search")]
    public async Task<ActionResult<PlaceSearchDto>> Search([FromBody] PlaceSearchRequest r, CancellationToken ct)
    {
        if (!places.IsConfigured)
            return StatusCode(503, new { message = "Google search is not turned on yet: the server has no GOOGLE_PLACES_API_KEY." });
        var type = r.Type?.Trim();
        var city = r.City?.Trim();
        if (type is not { Length: >= 2 and <= 100 }) return BadRequest(new { message = "Write what kind of business (2–100 characters)." });
        if (city is not { Length: >= 2 and <= 100 }) return BadRequest(new { message = "Write the city (2–100 characters)." });
        var language = Languages.Contains(r.Language) ? r.Language! : "he";
        if (r.PageToken is { Length: > 2000 }) return BadRequest(new { message = "Start the search again." });
        var country = r.Country?.Trim();
        if (country is { Length: > 100 }) return BadRequest(new { message = "The country name is too long." });
        var abroad = !Countries.IsIsrael(country);

        // Our own limit first: when it is reached, Google is not called at all.
        var usage = await UsageAsync(ct);
        if (usage.Today >= usage.DailyLimit)
            return StatusCode(429, new { message = $"Today's limit of {usage.DailyLimit} Google requests is used up. It resets at midnight (UTC).", usage });
        if (usage.Month >= usage.MonthlyLimit)
            return StatusCode(429, new { message = $"This month's limit of {usage.MonthlyLimit} Google requests is used up, to stay within Google's free allowance.", usage });

        await budget.CountAsync(ct);

        PlaceSearchPage page;
        try
        {
            page = await places.SearchTextAsync(abroad ? $"{type} {city} {country}" : $"{type} {city}", language,
                abroad ? Countries.Code(country) : "IL", string.IsNullOrWhiteSpace(r.PageToken) ? null : r.PageToken, ct);
        }
        catch (PlacesException ex)
        {
            return StatusCode(502, new { message = ex.Message, usage = await UsageAsync(ct) });
        }

        var results = await MarkAsync(page.Places, city, ct);
        return Ok(new PlaceSearchDto(results, page.NextPageToken, await UsageAsync(ct)));
    }

    /// <summary>Links a place to a business already in the list (the same business found again on Google).</summary>
    [HttpPost("link")]
    public async Task<IActionResult> Link([FromBody] LinkPlaceRequest r)
    {
        if (!IsPlaceId(r.PlaceId)) return BadRequest(new { message = "That is not a Google place ID." });
        var p = await db.Prospects.FirstOrDefaultAsync(x => x.Id == r.ProspectId);
        if (p is null) return NotFound();
        var other = await db.Prospects.AsNoTracking().Where(x => x.PlaceId == r.PlaceId && x.Id != r.ProspectId)
            .Select(x => new { x.Id, x.Name }).FirstOrDefaultAsync();
        if (other is not null) return Conflict(new { message = $"This Google place is already linked to “{other.Name}”.", id = other.Id });
        p.PlaceId = r.PlaceId;
        p.PlaceLinkedAt = DateTime.UtcNow;
        p.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpDelete("link/{prospectId:guid}")]
    public async Task<IActionResult> Unlink(Guid prospectId)
    {
        var p = await db.Prospects.FirstOrDefaultAsync(x => x.Id == prospectId);
        if (p is null) return NotFound();
        p.PlaceId = null;
        p.PlaceLinkedAt = null;
        p.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>
    /// Compares each result with the list: by place ID first, then by name and address (the same duplicate check as for
    /// imports). The comparison happens in memory; the Google names are not kept.
    /// </summary>
    private async Task<List<PlaceResultDto>> MarkAsync(List<PlaceHit> hits, string city, CancellationToken ct)
    {
        var rows = await db.Prospects.AsNoTracking()
            .Select(p => new { p.Id, p.Name, p.Phone, p.Website, p.Address, p.City, p.PlaceId, p.DoNotContact })
            .ToListAsync(ct);
        var byPlace = rows.Where(p => p.PlaceId != null).ToDictionary(p => p.PlaceId!);
        var byId = rows.ToDictionary(p => p.Id);
        // Businesses already linked to another place are not offered as look-alikes of a different place.
        var keys = rows.Select(p => ProspectMatcher.Key(p.Id, p.Name, p.Phone, p.Website, p.Address, p.City)).ToList();

        var result = new List<PlaceResultDto>(hits.Count);
        foreach (var h in hits)
        {
            if (byPlace.TryGetValue(h.PlaceId, out var linked))
            {
                result.Add(Dto(h, linked.DoNotContact ? PlaceState.DoNotContact : PlaceState.InList, linked.Id, linked.Name,
                    linked.DoNotContact ? "Asked not to be contacted." : null));
                continue;
            }
            var match = ProspectMatcher.Find(ProspectMatcher.Key(Guid.Empty, h.Name, null, null, h.Address, city),
                keys.Where(k => byId[k.Id].PlaceId is null));
            if (match is not null)
            {
                var p = byId[match.Id];
                result.Add(p.DoNotContact
                    ? Dto(h, PlaceState.DoNotContact, p.Id, p.Name, $"Looks like “{p.Name}”, who asked not to be contacted ({match.Reason}).")
                    : Dto(h, PlaceState.MaybeInList, p.Id, p.Name, match.Reason));
                continue;
            }
            result.Add(Dto(h, PlaceState.New, null, null, null));
        }
        return result;
    }

    private static PlaceResultDto Dto(PlaceHit h, PlaceState state, Guid? id, string? name, string? reason) =>
        new(h.PlaceId, h.Name, h.Address, h.PrimaryType, h.MapsUrl, h.BusinessStatus, state, id, name, reason);

    private Task<PlacesStatusDto> UsageAsync(CancellationToken ct = default) => budget.StatusAsync(places.IsConfigured, ct);
}
