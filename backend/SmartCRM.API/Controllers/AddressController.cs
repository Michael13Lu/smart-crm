using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartCRM.API.Services;

namespace SmartCRM.API.Controllers;

public record CitySuggestionDto(string Name, string NameEn);

/// <summary>
/// City and street suggestions: Israel from the official register on data.gov.il; the other countries the forms offer
/// from the city list bundled with the server (GeoNames). Streets only for Israel.
/// </summary>
[ApiController]
[Route("api/address")]
[Authorize]
public class AddressController(AddressBook book, WorldCities world) : ControllerBase
{
    /// <summary>
    /// Cities whose name starts with (then contains) the text. Israel (no country, or any spelling of it): Hebrew names with
    /// the English one beside them. Another listed country: its usual name, with the spelling the text matched beside it.
    /// A country not in the list: nothing.
    /// </summary>
    [HttpGet("cities")]
    public async Task<ActionResult<List<CitySuggestionDto>>> Cities([FromQuery] string? q, [FromQuery] string? country, CancellationToken ct)
    {
        if (q is not { Length: >= 1 and <= 100 } || country is { Length: > 100 }) return Ok(new List<CitySuggestionDto>());
        if (Countries.IsIsrael(country))
            return Ok((await book.CitiesAsync(q, ct)).Select(c => new CitySuggestionDto(c.Name, c.NameEn)).ToList());
        return Ok(Countries.Code(country) is { } code
            ? world.Find(code, q).Select(c => new CitySuggestionDto(c.Name, c.Matched)).ToList()
            : new List<CitySuggestionDto>());
    }

    /// <summary>Streets of the city (its Hebrew or English name) that start with (then contain) the text.</summary>
    [HttpGet("streets")]
    public async Task<ActionResult<List<string>>> Streets([FromQuery] string? city, [FromQuery] string? q, CancellationToken ct)
    {
        if (city is not { Length: >= 2 and <= 100 } || q is not { Length: >= 1 and <= 100 }) return Ok(new List<string>());
        return Ok(await book.StreetsAsync(city, q, ct));
    }
}
