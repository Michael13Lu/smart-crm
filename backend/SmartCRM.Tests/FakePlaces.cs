using SmartCRM.API.Services;

namespace SmartCRM.Tests;

/// <summary>What a Google search "returns" in tests; records each call so tests can count the requests Google would bill.</summary>
public sealed class FakePlaces : IPlacesClient
{
    public bool IsConfigured { get; set; } = true;
    public List<PlaceHit> Results { get; } = [];
    public string? NextPageToken { get; set; }
    /// <summary>When set, the search fails with this message (as for a refused key or Google's quota).</summary>
    public string? Fail { get; set; }
    public List<(string Query, string Language, string? Region, string? PageToken)> Calls { get; } = [];

    public Task<PlaceSearchPage> SearchTextAsync(string query, string language, string? regionCode, string? pageToken, CancellationToken ct = default)
    {
        Calls.Add((query, language, regionCode, pageToken));
        if (Fail is { } message) throw new PlacesException(message);
        return Task.FromResult(new PlaceSearchPage(Results.ToList(), NextPageToken));
    }
}
