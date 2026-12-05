namespace SmartCRM.API.Services;

/// <summary>Country names the forms offer (and their usual Hebrew/Russian spellings) → two-letter codes for Google.</summary>
public static class Countries
{
    private static readonly Dictionary<string, string> Codes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Israel"] = "IL", ["ישראל"] = "IL", ["Израиль"] = "IL",
        ["Russia"] = "RU", ["Россия"] = "RU", ["Ukraine"] = "UA", ["Украина"] = "UA", ["Belarus"] = "BY", ["Беларусь"] = "BY",
        ["Kazakhstan"] = "KZ", ["Казахстан"] = "KZ", ["Georgia"] = "GE", ["Грузия"] = "GE", ["Moldova"] = "MD", ["Молдова"] = "MD",
        ["Cyprus"] = "CY", ["Кипр"] = "CY", ["United States"] = "US", ["USA"] = "US", ["США"] = "US", ["Canada"] = "CA",
        ["United Kingdom"] = "GB", ["UK"] = "GB", ["Germany"] = "DE", ["Германия"] = "DE", ["France"] = "FR", ["Italy"] = "IT",
        ["Spain"] = "ES", ["Netherlands"] = "NL", ["Poland"] = "PL", ["Польша"] = "PL",
    };

    /// <summary>Empty, or any spelling of Israel.</summary>
    public static bool IsIsrael(string? country) => string.IsNullOrWhiteSpace(country) || Code(country) == "IL";

    /// <summary>The two-letter code, or null for a country not in the list (then Google gets no preference).</summary>
    public static string? Code(string? country) =>
        country is not null && Codes.TryGetValue(country.Trim(), out var code) ? code : null;
}
