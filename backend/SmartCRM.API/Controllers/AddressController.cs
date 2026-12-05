using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartCRM.API.Services;

namespace SmartCRM.API.Controllers;

public record CitySuggestionDto(string Name, string NameEn);

/// <summary>City and street suggestions for addresses in Israel (the official register on data.gov.il).</summary>
[ApiController]
[Route("api/address")]
[Authorize]
public class AddressController(AddressBook book) : ControllerBase
{
    /// <summary>Localities whose Hebrew or English name starts with (then contains) the text.</summary>
    [HttpGet("cities")]
    public async Task<ActionResult<List<CitySuggestionDto>>> Cities([FromQuery] string? q, CancellationToken ct)
    {
        if (q is not { Length: >= 1 and <= 100 }) return Ok(new List<CitySuggestionDto>());
        return Ok((await book.CitiesAsync(q, ct)).Select(c => new CitySuggestionDto(c.Name, c.NameEn)).ToList());
    }

    /// <summary>Streets of the city (its Hebrew or English name) that start with (then contain) the text.</summary>
    [HttpGet("streets")]
    public async Task<ActionResult<List<string>>> Streets([FromQuery] string? city, [FromQuery] string? q, CancellationToken ct)
    {
        if (city is not { Length: >= 2 and <= 100 } || q is not { Length: >= 1 and <= 100 }) return Ok(new List<string>());
        return Ok(await book.StreetsAsync(city, q, ct));
    }
}
