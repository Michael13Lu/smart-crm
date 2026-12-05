using System.Globalization;

namespace SmartCRM.API.Services;

/// <summary>A city outside Israel: its usual name, other spellings (Latin without accents, Russian, Hebrew), people.</summary>
public record WorldCity(string Name, string[] Others, int Population);

/// <summary>What the City field suggests: the name to fill in, and the other spelling the text matched ("" when it matched the name).</summary>
public record CityMatch(string Name, string Matched);

/// <summary>
/// City suggestions for the countries the CRM offers, other than Israel: cities with 5,000+ people from GeoNames
/// (geonames.org, CC BY 4.0), shipped with the server — no requests to anyone, nothing to pay.
/// </summary>
public sealed class WorldCities
{
    private readonly Lazy<Dictionary<string, List<(WorldCity City, string[] Keys)>>> byCountry;

    public WorldCities() : this(ReadBundled) { }

    /// <summary>For tests: any list of lines in the bundled file's format.</summary>
    public WorldCities(Func<IEnumerable<string>> lines) =>
        byCountry = new(() => Parse(lines()), LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Cities of the country (two-letter code) whose name or other spelling starts with the text, then contains it; bigger first.</summary>
    public List<CityMatch> Find(string countryCode, string query)
    {
        var q = AddressBook.Key(query);
        if (q.Length == 0 || !byCountry.Value.TryGetValue(countryCode.ToUpperInvariant(), out var cities)) return [];
        var found = new List<CityMatch>();
        var seen = new HashSet<string>();
        foreach (var pass in new Func<string, bool>[] { k => k.StartsWith(q, StringComparison.Ordinal), k => k.Contains(q, StringComparison.Ordinal) })
        {
            foreach (var (city, keys) in cities)
            {
                if (found.Count == AddressBook.MaxSuggestions) return found;
                var hit = Array.FindIndex(keys, k => pass(k));
                if (hit < 0 || !seen.Add(city.Name)) continue;
                found.Add(new CityMatch(city.Name, hit == 0 ? "" : city.Others[hit - 1]));
            }
        }
        return found;
    }

    /// <summary>Lines "CC&lt;tab&gt;population&lt;tab&gt;name&lt;tab&gt;other|names"; lines starting with # are comments.</summary>
    private static Dictionary<string, List<(WorldCity, string[])>> Parse(IEnumerable<string> lines)
    {
        var result = new Dictionary<string, List<(WorldCity, string[])>>();
        foreach (var line in lines)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var parts = line.Split('\t');
            if (parts.Length < 3 || parts[2].Length == 0) continue;
            var others = parts.Length > 3 ? parts[3].Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [];
            var city = new WorldCity(parts[2].Trim(), others, int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0);
            var keys = new[] { city.Name }.Concat(others).Select(AddressBook.Key).ToArray();
            if (!result.TryGetValue(parts[0], out var list)) result[parts[0]] = list = [];
            list.Add((city, keys));
        }
        foreach (var list in result.Values) list.Sort((a, b) => b.Item1.Population.CompareTo(a.Item1.Population));
        return result;
    }

    private static IEnumerable<string> ReadBundled()
    {
        using var stream = typeof(WorldCities).Assembly.GetManifestResourceStream("world-cities.tsv")
            ?? throw new InvalidOperationException("world-cities.tsv is not bundled with the server.");
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line) yield return line;
    }
}
