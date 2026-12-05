namespace SmartCRM.API.Services;

/// <summary>
/// Local development only (ASPNETCORE_ENVIRONMENT=Development and PLACES_DEMO=true): made-up businesses instead of Google,
/// so the search page can be tried without a key or a billing account. Never registered in production.
/// </summary>
public sealed class DemoPlacesClient : IPlacesClient
{
    public bool IsConfigured => true;

    public Task<PlaceSearchPage> SearchTextAsync(string query, string language, string? regionCode, string? pageToken, CancellationToken ct = default)
    {
        var page = pageToken == "demo-page-2" ? 2 : 1;
        var places = Enumerable.Range(1, page == 1 ? 6 : 3).Select(i =>
        {
            var n = (page - 1) * 6 + i;
            return new PlaceHit(
                $"demo_place_{n:D10}",
                $"TEST — Demo business {n}",
                $"Demo street {n}, {query}, {regionCode ?? "somewhere"}",
                n % 3 == 0 ? "beauty_salon" : "dentist",
                null,
                n == 5 ? "CLOSED_PERMANENTLY" : "OPERATIONAL");
        }).ToList();
        return Task.FromResult(new PlaceSearchPage(places, page == 1 ? "demo-page-2" : null));
    }
}
