using System.Text.RegularExpressions;

namespace SmartCRM.API.Services;

public enum LocationFit
{
    /// <summary>Nothing says where the worker must be, or Israel is allowed.</summary>
    Open,
    /// <summary>A place is named but it is not clear that it binds the worker ("Remote (US)", "Europe only").</summary>
    Unclear,
    /// <summary>The worker must be somewhere else (residence, citizenship, work authorization).</summary>
    Excluded,
}

public sealed record LocationVerdict(LocationFit Fit, string? Detail)
{
    public static readonly LocationVerdict Open = new(LocationFit.Open, null);
}

/// <summary>
/// Where the worker has to be, as opposed to where the client is: "US only", "must be based in Portugal",
/// "US citizens", "authorized to work in the UK" bind the worker (Michael works from Israel);
/// "a US-based startup" or "my shop in Brazil" only say where the client is and are not read as a limit.
/// A job board's own region list (Himalayas, Jobicy, We Work Remotely) is used when it has one.
/// </summary>
public static class WorkerLocation
{
    /// <summary>Places that include a worker in Israel.</summary>
    private static readonly string[] OpenPlaces =
    [
        "israel", "worldwide", "anywhere", "anywhere in the world", "global", "globally", "international",
        "emea", "middle east", "any country", "any location", "remote",
    ];

    /// <summary>Places that may or may not include Israel: asked, not refused.</summary>
    private static readonly string[] VaguePlaces = ["europe", "european", "asia", "apac", "cet", "gmt", "utc", "timezone"];

    /// <summary>Upper-case abbreviations: matched case-sensitively, so "contact us only" is not "US only".</summary>
    private static readonly string[] Abbreviations = ["US", "USA", "U.S.", "U.S.A.", "UK", "U.K.", "EU", "EEA", "UAE", "LATAM", "APAC", "EMEA", "ANZ"];

    private static readonly string[] Names =
    [
        "United States", "United States of America", "America", "North America", "Canada", "United Kingdom", "Britain",
        "Great Britain", "England", "Scotland", "Ireland", "Australia", "New Zealand", "India", "Pakistan", "Bangladesh",
        "Sri Lanka", "Nepal", "Philippines", "Indonesia", "Vietnam", "Malaysia", "Singapore", "Thailand", "China",
        "Japan", "Korea", "South Korea", "Nigeria", "Kenya", "Ghana", "Egypt", "Morocco", "South Africa", "Africa",
        "Brazil", "Portugal", "Spain", "France", "Germany", "Netherlands", "Belgium", "Italy", "Poland", "Romania",
        "Ukraine", "Russia", "Belarus", "Kazakhstan", "Turkey", "Sweden", "Norway", "Denmark", "Finland", "Switzerland",
        "Austria", "Czech Republic", "Czechia", "Slovakia", "Hungary", "Greece", "Bulgaria", "Serbia", "Croatia",
        "Slovenia", "Lithuania", "Latvia", "Estonia", "Albania", "Andorra", "Mexico", "Argentina", "Colombia", "Chile", "Peru",
        "Latin America", "South America", "Central America", "Europe", "European Union", "Asia", "Saudi Arabia",
        "Dubai", "Qatar", "Israel", "Middle East",
        // Nationalities that are not also language names ("only in Spanish" is about the language, not the worker)
        "American", "Canadian", "British", "Irish", "Australian", "Indian", "Pakistani", "Filipino", "Brazilian",
        "Mexican", "European", "Israeli", "Nigerian", "Egyptian",
    ];

    private const RegexOptions Opts = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static readonly string Place = "(?<p>"
        + "(?-i:" + string.Join("|", Abbreviations.OrderByDescending(a => a.Length).Select(Regex.Escape)) + ")"
        + "|" + string.Join("|", Names.OrderByDescending(n => n.Length).Select(n => Regex.Escape(n).Replace(@"\ ", @"\s+")))
        + ")";

    // A place is never part of a longer word: "Indiana" is not "India", "USAGE" is not "USA"
    private static readonly string P = $@"(?<![\p{{L}}\p{{N}}]){Place}(?![\p{{L}}\p{{N}}])";
    private const string People = @"(?:based|located|residents?|citizens?|candidates?|applicants?|freelancers?|developers?|engineers?|talent|people|workers?|contractors?|nationals?)";

    /// <summary>Phrases that bind the worker to the place.</summary>
    private static readonly Regex[] Binding =
    [
        // "US only", "USA-based only", "US residents only", "(Brazil only)"
        new($@"{P}(?:\s*[-–]?\s*{People})?\s*[-–,(]?\s*only\b", Opts),
        // "only from India", "only Indian freelancers", "only for candidates in the UK"
        new($@"\bonly\s+(?:for\s+|from\s+|in\s+|within\s+)?(?:the\s+)?(?:{People}\s+)?(?:(?:from|in|within|based\s+in|located\s+in|living\s+in)\s+)?(?:the\s+)?{P}", Opts),
        // "must be based in Portugal", "you need to live in Germany"
        new($@"\b(?:must|should|need\s+to|needs\s+to|have\s+to|has\s+to|required\s+to)\s+(?:be\s+)?(?:physically\s+)?(?:based|located|residing|reside|live|living|resident)\s+(?:in|within)\s+(?:the\s+)?{P}", Opts),
        // "US citizens", "UK citizenship", "Indian nationals"
        new($@"{P}\s+(?:citizens?|citizenship|nationals?|nationality|permanent\s+residents?|passport\s+holders?)\b", Opts),
        // "citizens of Canada", "residents of the EU only"
        new($@"\b(?:citizens?|residents?|nationals?)\s+of\s+(?:the\s+)?{P}", Opts),
        // "authorized to work in the US", "right to work in the UK", "eligible to work in Canada"
        new($@"\b(?:authori[sz]ed|eligible|right|permitted|legally\s+able|able\s+to\s+legally)\s+to\s+work\s+(?:in|within|for)\s+(?:the\s+)?{P}", Opts),
    ];

    /// <summary>Requirements that bind the worker without naming a place.</summary>
    private static readonly (Regex Rule, string What)[] BindingWithoutPlace =
    [
        (new(@"\bsecurity\s+clearance\b", Opts), "security clearance"),
        (new(@"\bW-?2\s+(?:only|employees?|position|role|contract)\b", Opts), "US payroll (W-2)"),
    ];

    /// <summary>Things worth asking about before a bid.</summary>
    private static readonly (Regex Rule, string What)[] Vague =
    [
        (new(@"\bremote\s*\((?<w>[^)\n]{2,40})\)", Opts), "remote ({0})"),
        (new(@"\b(?:on-?site|in[- ]office|in[- ]person)\s+(?:work|role|position|job|only|required|presence|days?)\b", Opts), "on-site work mentioned"),
        (new(@"\b(?:work(?:ing)?)\s+(?:on-?site|from\s+(?:our|the)\s+office)\b", Opts), "on-site work mentioned"),
        (new(@"\bwork\s+(?:authori[sz]ation|permit|visa)\b", Opts), "work authorization mentioned"),
        (new(@"\bvisa\s+sponsorship\b", Opts), "work authorization mentioned"),
    ];

    /// <summary>A preference is not a limit: "US citizens preferred", "EU timezone is a plus".</summary>
    private static readonly Regex Preference = new(@"^[^.\n]{0,30}?\b(?:preferred|a\s+plus|is\s+a\s+bonus|nice\s+to\s+have|ideally)\b", Opts);

    private static readonly Regex OpenWords = new(@"\b(?:worldwide|anywhere\s+in\s+the\s+world|work\s+from\s+anywhere|any\s+country|open\s+to\s+all\s+countries|globally)\b", Opts);

    /// <summary>
    /// <paramref name="regions"/>: the platform's own list of where the job is open (null when it has none).
    /// <paramref name="text"/>: title and description.
    /// </summary>
    public static LocationVerdict Check(IReadOnlyList<string>? regions, string text)
    {
        if (regions is { Count: > 0 } && FromRegions(regions) is { } byRegion && byRegion.Fit != LocationFit.Open)
            return byRegion;

        var unclear = new List<string>();
        foreach (var rule in Binding)
        {
            foreach (Match m in rule.Matches(text))
            {
                var place = m.Groups["p"].Value.Trim();
                if (IsOpen(place)) continue;
                var tail = text.Substring(m.Index + m.Length, Math.Min(40, text.Length - m.Index - m.Length));
                if (Preference.IsMatch(tail) || IsVague(place)) { unclear.Add(Clip(m.Value)); continue; }
                // "US only" next to "worldwide" contradicts itself: ask
                return OpenWords.IsMatch(text)
                    ? new(LocationFit.Unclear, Clip(m.Value))
                    : new(LocationFit.Excluded, Clip(m.Value));
            }
        }
        foreach (var (rule, what) in BindingWithoutPlace)
            if (rule.IsMatch(text)) return new(LocationFit.Excluded, what);

        foreach (var (rule, what) in Vague)
        {
            var m = rule.Match(text);
            if (!m.Success) continue;
            var where = m.Groups["w"].Value.Trim();
            if (where.Length > 0 && (IsOpen(where) || !Names.Concat(Abbreviations).Concat(VaguePlaces)
                    .Any(n => Regex.IsMatch(where, $@"(?<![\p{{L}}])({Regex.Escape(n)})(?![\p{{L}}])", n.All(char.IsUpper) ? RegexOptions.None : Opts))))
                continue; // "Remote (worldwide)", "Remote (contract)": nothing to ask
            unclear.Add(string.Format(what, Clip(where)));
        }
        return unclear.Count > 0 ? new(LocationFit.Unclear, unclear[0]) : LocationVerdict.Open;
    }

    /// <summary>
    /// A job board's region list: open if any region includes Israel; vague ("Europe") or only unknown names → a question;
    /// otherwise the listed countries are where the hire must be, and Israel is not one of them.
    /// </summary>
    public static LocationVerdict? FromRegions(IReadOnlyList<string> regions)
    {
        var list = regions.Select(r => r.Trim()).Where(r => r.Length > 0).ToList();
        if (list.Count == 0) return null;
        if (list.Any(IsOpen)) return LocationVerdict.Open;
        var shown = string.Join(", ", list.Take(4)) + (list.Count > 4 ? $" and {list.Count - 4} more" : "");
        return list.Any(IsVague) || !list.Any(IsKnownPlace)
            ? new(LocationFit.Unclear, shown)
            : new(LocationFit.Excluded, shown);
    }

    private static bool IsOpen(string place) =>
        OpenPlaces.Any(o => Regex.IsMatch(place, $@"(?<![\p{{L}}]){Regex.Escape(o)}(?![\p{{L}}])", Opts))
        || place.Equals("Israeli", StringComparison.OrdinalIgnoreCase);

    private static bool IsVague(string place) =>
        VaguePlaces.Any(v => Regex.IsMatch(place, $@"(?<![\p{{L}}]){Regex.Escape(v)}(?![\p{{L}}])", Opts));

    private static bool IsKnownPlace(string region)
    {
        var r = region.Replace(" Only", "", StringComparison.OrdinalIgnoreCase).Trim();
        return Abbreviations.Contains(r) || Names.Contains(r, StringComparer.OrdinalIgnoreCase)
               || r.Equals("United States Only", StringComparison.OrdinalIgnoreCase);
    }

    private static string Clip(string s)
    {
        s = Regex.Replace(s, @"\s+", " ").Trim(' ', '(', ')', ',', '-', '–');
        return s.Length <= 60 ? s : s[..59] + "…";
    }
}
