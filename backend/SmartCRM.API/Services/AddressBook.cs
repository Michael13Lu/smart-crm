using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SmartCRM.API.Services;

/// <summary>A locality in Israel's official register: Hebrew name, the English one (may be empty), the register code.</summary>
public record IsraelCity(int Code, string Name, string NameEn);

/// <summary>The official lists of localities and streets (Israel's open data, data.gov.il; free, no key).</summary>
public interface IAddressSource
{
    Task<List<IsraelCity>> CitiesAsync(CancellationToken ct = default);
    Task<List<string>> StreetsAsync(int cityCode, CancellationToken ct = default);
}

/// <summary>Reads the Central Bureau of Statistics lists published on data.gov.il (CKAN datastore API).</summary>
public sealed class GovIlAddressSource(IHttpClientFactory clients) : IAddressSource
{
    public const string ClientName = "data.gov.il";

    private const string Api = "https://data.gov.il/api/3/action/datastore_search";
    private const string CitiesResource = "5c78e9fa-c2e2-4771-93ff-7f400a12f7ba";
    private const string StreetsResource = "9ad3862c-8391-4b2f-84a4-2d4c68625f4b";

    public async Task<List<IsraelCity>> CitiesAsync(CancellationToken ct = default)
    {
        var rows = await RecordsAsync($"{Api}?resource_id={CitiesResource}&limit=5000", ct);
        return rows
            .Select(r => new IsraelCity(Int(r, "סמל_ישוב"), AddressBook.Tidy(Str(r, "שם_ישוב")), TitleCase(AddressBook.Tidy(Str(r, "שם_ישוב_לועזי")))))
            .Where(c => c.Code > 0 && c.Name.Length > 0)
            .ToList();
    }

    public async Task<List<string>> StreetsAsync(int cityCode, CancellationToken ct = default)
    {
        var filter = Uri.EscapeDataString(JsonSerializer.Serialize(new Dictionary<string, int> { ["סמל_ישוב"] = cityCode }));
        var rows = await RecordsAsync($"{Api}?resource_id={StreetsResource}&filters={filter}&limit=5000", ct);
        // Code 9000+ rows name the locality itself or its neighbourhoods without streets; they are not streets.
        return rows.Where(r => Int(r, "סמל_רחוב") is > 0 and < 9000)
            .Select(r => AddressBook.Tidy(Str(r, "שם_רחוב")))
            .Where(s => s.Length > 0)
            .Distinct()
            .ToList();
    }

    private async Task<List<JsonElement>> RecordsAsync(string url, CancellationToken ct)
    {
        using var res = await clients.CreateClient(ClientName).GetAsync(url, ct);
        res.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStreamAsync(ct));
        return doc.RootElement.GetProperty("result").GetProperty("records").EnumerateArray().Select(e => e.Clone()).ToList();
    }

    private static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) ? v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.ToString() : "";

    private static int Int(JsonElement e, string name) =>
        int.TryParse(Str(e, name).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;

    /// <summary>"TEL AVIV - YAFO" → "Tel Aviv - Yafo".</summary>
    private static string TitleCase(string s) => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(s.ToLowerInvariant());
}

/// <summary>
/// City and street suggestions for the business form. The lists are read once a day and kept in memory
/// (about 1,300 localities; streets per city on first use). When data.gov.il is down, there are simply no suggestions.
/// </summary>
public sealed partial class AddressBook(IAddressSource source, ILogger<AddressBook> log)
{
    public const int MaxSuggestions = 10;
    private static readonly TimeSpan Keep = TimeSpan.FromHours(24);

    private (DateTime At, List<IsraelCity> Cities)? cities;
    private readonly ConcurrentDictionary<int, (DateTime At, List<string> Streets)> streets = new();
    private readonly SemaphoreSlim citiesLock = new(1, 1);

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    /// <summary>Trims and collapses spaces ("תל אביב -  יפו " → "תל אביב - יפו").</summary>
    public static string Tidy(string s) => Spaces().Replace(s, " ").Trim();

    /// <summary>For comparing: lower case, no quotes or dashes ("ק\"ש" = "קש", "Tel-Aviv" = "tel aviv").</summary>
    public static string Key(string s) =>
        Tidy(new string(s.ToLowerInvariant().Select(c => c is '"' or '\'' or '`' or '״' or '׳' or '-' or '–' ? ' ' : c).ToArray()));

    /// <summary>Names that start with the text first, then names that contain it; at most <see cref="MaxSuggestions"/>.</summary>
    public static List<T> Match<T>(IEnumerable<T> items, string query, params Func<T, string>[] names)
    {
        var q = Key(query);
        if (q.Length == 0) return [];
        var keyed = items.Select(i => (Item: i, Keys: names.Select(n => Key(n(i))).Where(k => k.Length > 0).ToList())).ToList();
        return keyed.Where(x => x.Keys.Any(k => k.StartsWith(q, StringComparison.Ordinal)))
            .OrderBy(x => x.Keys.Min(k => k.Length))
            .Concat(keyed.Where(x => !x.Keys.Any(k => k.StartsWith(q, StringComparison.Ordinal)) && x.Keys.Any(k => k.Contains(q, StringComparison.Ordinal))))
            .Select(x => x.Item)
            .Take(MaxSuggestions)
            .ToList();
    }

    public async Task<List<IsraelCity>> CitiesAsync(string query, CancellationToken ct = default) =>
        Match(await AllCitiesAsync(ct), query, c => c.Name, c => c.NameEn);

    /// <summary>Streets of a city given by its Hebrew or English name; nothing for a city the register does not know.</summary>
    public async Task<List<string>> StreetsAsync(string city, string query, CancellationToken ct = default)
    {
        var key = Key(city);
        var found = (await AllCitiesAsync(ct)).FirstOrDefault(c => Key(c.Name) == key || (c.NameEn.Length > 0 && Key(c.NameEn) == key));
        if (found is null) return [];
        if (!streets.TryGetValue(found.Code, out var cached) || DateTime.UtcNow - cached.At > Keep)
        {
            try
            {
                cached = (DateTime.UtcNow, await source.StreetsAsync(found.Code, ct));
                streets[found.Code] = cached;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
            {
                log.LogWarning("Street list for {City} is unavailable: {Error}", found.Code, ex.GetType().Name);
                return [];
            }
        }
        return Match(cached.Streets, query, s => s);
    }

    private async Task<List<IsraelCity>> AllCitiesAsync(CancellationToken ct)
    {
        if (cities is { } c && DateTime.UtcNow - c.At < Keep) return c.Cities;
        await citiesLock.WaitAsync(ct);
        try
        {
            if (cities is { } again && DateTime.UtcNow - again.At < Keep) return again.Cities;
            var list = await source.CitiesAsync(ct);
            cities = (DateTime.UtcNow, list);
            return list;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
        {
            log.LogWarning("City list is unavailable: {Error}", ex.GetType().Name);
            return cities?.Cities ?? [];
        }
        finally
        {
            citiesLock.Release();
        }
    }
}
