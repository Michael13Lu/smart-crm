using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace SmartCRM.API.Services;

/// <summary>
/// One business as Google shows it in a search. Shown to the user and then dropped: Google's terms allow keeping
/// only the place ID, so nothing here except PlaceId is ever saved or logged.
/// </summary>
public sealed record PlaceHit(string PlaceId, string Name, string? Address, string? PrimaryType, string? MapsUrl, string? BusinessStatus);

/// <summary>Up to 20 businesses; NextPageToken asks Google for the next 20 (each page is a separate, billed request).</summary>
public sealed record PlaceSearchPage(List<PlaceHit> Places, string? NextPageToken);

/// <summary>A Google answer the user should see in plain words (bad key, Google's quota reached, Google unreachable).</summary>
public sealed class PlacesException(string message) : Exception(message);

/// <summary>Text Search of Google Places API (New). Swapped for a fake in tests.</summary>
public interface IPlacesClient
{
    /// <summary>False when GOOGLE_PLACES_API_KEY is not set: the search page then explains how to turn it on.</summary>
    bool IsConfigured { get; }
    /// <param name="regionCode">Two-letter country code ("IL") the results lean to; null = no preference.</param>
    Task<PlaceSearchPage> SearchTextAsync(string query, string language, string? regionCode, string? pageToken, CancellationToken ct = default);
}

public sealed class GooglePlacesClient(HttpClient http, ILogger<GooglePlacesClient> log) : IPlacesClient
{
    /// <summary>
    /// The fields asked for, and so the price: Google bills a request at the dearest field in it.
    /// All of these are "Text Search Pro" (5,000 free a month) or free ID fields. Phone, website, rating, reviews
    /// and opening hours are "Enterprise" (1,000 free, then $35 per 1,000): never add them here — a test guards this.
    /// </summary>
    /// <summary>The request body; empty parts are left out (Google refuses some of them as null).</summary>
    public static Dictionary<string, object> Body(string query, string language, string? regionCode, string? pageToken)
    {
        var body = new Dictionary<string, object> { ["textQuery"] = query, ["languageCode"] = language, ["pageSize"] = 20 };
        if (!string.IsNullOrEmpty(regionCode)) body["regionCode"] = regionCode;
        if (!string.IsNullOrEmpty(pageToken)) body["pageToken"] = pageToken;
        return body;
    }

    public const string FieldMask =
        "places.id,places.displayName,places.formattedAddress,places.primaryType,places.googleMapsUri,places.businessStatus,nextPageToken";

    private const string Url = "https://places.googleapis.com/v1/places:searchText";

    private readonly string? _key = Environment.GetEnvironmentVariable("GOOGLE_PLACES_API_KEY")?.Trim();

    public bool IsConfigured => !string.IsNullOrEmpty(_key);

    public async Task<PlaceSearchPage> SearchTextAsync(string query, string language, string? regionCode, string? pageToken, CancellationToken ct = default)
    {
        if (!IsConfigured) throw new PlacesException("Google search is not turned on: GOOGLE_PLACES_API_KEY is not set on the server.");

        // The key travels in a header, never in the URL, so it cannot end up in a log.
        using var req = new HttpRequestMessage(HttpMethod.Post, Url)
        {
            Content = JsonContent.Create(Body(query, language, regionCode, pageToken)),
        };
        req.Headers.Add("X-Goog-Api-Key", _key);
        req.Headers.Add("X-Goog-FieldMask", FieldMask);

        HttpResponseMessage res;
        try
        {
            res = await http.SendAsync(req, ct);
        }
        catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException) && !ct.IsCancellationRequested)
        {
            log.LogWarning("Google Places search failed: {Error}", ex.GetType().Name);
            throw new PlacesException("Google did not answer. Try again in a minute.");
        }

        using (res)
        {
            if (!res.IsSuccessStatusCode)
            {
                // Only the status: the body may echo the query, and the CRM keeps no Google content in its logs.
                log.LogWarning("Google Places search returned {Status}", (int)res.StatusCode);
                throw new PlacesException(res.StatusCode switch
                {
                    HttpStatusCode.TooManyRequests =>
                        "Google's daily limit for this key is reached (the quota set in Google Cloud). The search works again tomorrow.",
                    HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized =>
                        "Google refused the key: check that \"Places API (New)\" is enabled, billing is on, and the key allows this API.",
                    HttpStatusCode.BadRequest => "Google did not accept the search. Try other words.",
                    _ => "Google could not search right now. Try again later.",
                });
            }

            var body = await res.Content.ReadFromJsonAsync<JsonElement>(ct);
            return Parse(body);
        }
    }

    public static PlaceSearchPage Parse(JsonElement body)
    {
        var list = new List<PlaceHit>();
        if (body.ValueKind == JsonValueKind.Object && body.TryGetProperty("places", out var places) && places.ValueKind == JsonValueKind.Array)
        {
            foreach (var p in places.EnumerateArray())
            {
                var id = Str(p, "id");
                if (string.IsNullOrEmpty(id)) continue;
                var name = p.TryGetProperty("displayName", out var dn) && dn.ValueKind == JsonValueKind.Object ? Str(dn, "text") : null;
                list.Add(new PlaceHit(id, name ?? "(no name)", Str(p, "formattedAddress"), Str(p, "primaryType"),
                    Str(p, "googleMapsUri"), Str(p, "businessStatus")));
            }
        }
        var next = body.ValueKind == JsonValueKind.Object ? Str(body, "nextPageToken") : null;
        return new PlaceSearchPage(list, string.IsNullOrEmpty(next) ? null : next);
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
