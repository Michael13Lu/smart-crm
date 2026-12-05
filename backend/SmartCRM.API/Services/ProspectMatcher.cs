using System.Text;
using System.Text.RegularExpressions;

namespace SmartCRM.API.Services;

public enum DuplicateKind { None, Possible, Exact }

/// <summary>How one business compares with one already in the list, and why.</summary>
public record DuplicateMatch(DuplicateKind Kind, Guid Id, string Name, string Reason);

/// <summary>A business reduced to what is compared: normalised phone, site host, name variants, address and city.</summary>
public sealed record ProspectKey(Guid Id, string Name, string? Phone, string? Host, IReadOnlyList<string> Names, string? Address, string? City);

/// <summary>
/// Decides whether two businesses are the same one. A chain's branches share a call-centre phone, a website and
/// often a name, so none of those alone is proof:
/// <list type="bullet">
/// <item>Exact — same phone or site AND (same address, or a similar name while the addresses do not contradict).</item>
/// <item>Possible — same phone, same site, or a similar name in the same city/address. Never dropped silently: the user decides.</item>
/// </list>
/// The original spelling is stored as entered; only these comparison keys are normalised.
/// </summary>
public static class ProspectMatcher
{
    public static ProspectKey Key(Guid id, string name, string? phone, string? website, string? address, string? city) =>
        new(id, name, PhoneKey(phone), HostKey(website), NameKeys(name), AddressKey(address), AddressKey(city));

    /// <summary>The strongest match among the existing businesses (exact before possible), or null.</summary>
    public static DuplicateMatch? Find(ProspectKey candidate, IEnumerable<ProspectKey> existing)
    {
        DuplicateMatch? possible = null;
        foreach (var e in existing)
        {
            if (e.Id == candidate.Id) continue;
            var (kind, reason) = Compare(candidate, e);
            if (kind == DuplicateKind.Exact) return new(kind, e.Id, e.Name, reason);
            if (kind == DuplicateKind.Possible) possible ??= new(kind, e.Id, e.Name, reason);
        }
        return possible;
    }

    public static (DuplicateKind Kind, string Reason) Compare(ProspectKey a, ProspectKey b)
    {
        var samePhone = a.Phone is not null && a.Phone == b.Phone;
        var sameSite = a.Host is not null && a.Host == b.Host;
        var sameAddress = a.Address is not null && a.Address == b.Address;
        var addressesDiffer = a.Address is not null && b.Address is not null && a.Address != b.Address;
        var similarName = Similar(a.Names, b.Names);
        var sameCity = a.City is not null && a.City == b.City;

        if ((samePhone || sameSite) && (sameAddress || (similarName && !addressesDiffer)))
            return (DuplicateKind.Exact, $"Already in the list: {b.Name}");
        if (samePhone) return (DuplicateKind.Possible, $"Possible duplicate of {b.Name}: same phone{Branch(addressesDiffer)}");
        if (sameSite) return (DuplicateKind.Possible, $"Possible duplicate of {b.Name}: same website{Branch(addressesDiffer)}");
        if (similarName && (sameAddress || sameCity))
            return (DuplicateKind.Possible, $"Possible duplicate of {b.Name}: similar name, same {(sameAddress ? "address" : "city")}");
        return (DuplicateKind.None, "");
    }

    /// <summary>Same name, phone, site, address and city once normalised: an edit that leaves these alone changes nothing about duplicates.</summary>
    public static bool SameIdentity(ProspectKey a, ProspectKey b) =>
        a.Phone == b.Phone && a.Host == b.Host && a.Address == b.Address && a.City == b.City && a.Names.SequenceEqual(b.Names);

    private static string Branch(bool addressesDiffer) => addressesDiffer ? ", different address (another branch?)" : "";

    /// <summary>Israeli numbers compared without the country code: "+972 50-123-4567" = "050 1234567".</summary>
    public static string? PhoneKey(string? phone)
    {
        var d = Regex.Replace(phone ?? "", @"\D", "");
        if (d.StartsWith("972")) d = d[3..];
        d = d.TrimStart('0');
        return d.Length >= 7 ? d : null;
    }

    public static string? HostKey(string? website) =>
        SiteAuditor.TryNormalize(website, out var u) ? u.Host.Replace("www.", "").ToLowerInvariant() : null;

    // Legal-form words that do not tell two businesses apart.
    private static readonly HashSet<string> LegalWords = ["ltd", "inc", "llc", "co", "בעמ", "ооо"];

    /// <summary>The name as a whole, without its brackets, and the part in brackets: "מוסך גבע (Geva Auto Repair)" gives three keys.</summary>
    public static IReadOnlyList<string> NameKeys(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return [];
        var inBrackets = Regex.Matches(name, @"\(([^)]*)\)").Select(m => m.Groups[1].Value);
        var outside = Regex.Replace(name, @"\([^)]*\)", " ");
        return new[] { name, outside }.Concat(inBrackets).Select(NormaliseName)
            .Where(k => k.Length >= 2).Distinct().ToList();
    }

    private static string NormaliseName(string s) =>
        string.Join(' ', Words(s).Where(w => !LegalWords.Contains(w)));

    /// <summary>Same key, or one contains the other when the shorter is long enough to mean something ("Ron Garage" / "Ron Garage Jaffa").</summary>
    private static bool Similar(IReadOnlyList<string> a, IReadOnlyList<string> b) =>
        a.Any(x => b.Any(y => x == y || (Math.Min(x.Length, y.Length) >= 5 && (x.Contains(y) || y.Contains(x)))));

    // Street words that are written in many ways.
    private static readonly HashSet<string> StreetWords = ["st", "street", "rd", "road", "ave", "רח", "רחוב", "ул", "улица"];

    public static string? AddressKey(string? address)
    {
        if (string.IsNullOrWhiteSpace(address)) return null;
        var key = string.Join(' ', Words(address).Where(w => !StreetWords.Contains(w)));
        return key.Length >= 2 ? key : null;
    }

    /// <summary>Lower-case letters and digits; quotes vanish (בע"מ → בעמ), everything else splits words.</summary>
    private static IEnumerable<string> Words(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s.ToLowerInvariant())
        {
            if (c is '"' or '\'' or '״' or '׳' or '`' or '’') continue;
            sb.Append(char.IsLetterOrDigit(c) ? c : ' ');
        }
        return sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }
}
