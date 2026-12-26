using System.Globalization;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Services;

/// <summary>The rules of the price list, the same on the site and for assistants: what is allowed, and the history of every change.</summary>
public static class PriceList
{
    public const int MaxName = 150, MaxCategory = 60, MaxDescription = 1000, MaxText = 500;
    public const decimal MaxMoney = 10_000_000, MaxHours = 10_000;
    public static readonly string[] Currencies = ["ILS", "USD", "EUR"];

    /// <summary>What is wrong with the item, in words for the user; null = nothing. Also tidies its texts.</summary>
    public static string? Check(ServiceOffer o)
    {
        o.Name = o.Name.Trim();
        o.Category = Tidy(o.Category);
        o.Description = Tidy(o.Description);
        o.Extras = Tidy(o.Extras);
        o.Terms = Tidy(o.Terms);
        if (o.Name.Length == 0) return "Enter a name.";
        foreach (var (label, text, max) in new[] { ("Name", o.Name, MaxName), ("Category", o.Category, MaxCategory), ("Description", o.Description, MaxDescription), ("Extra costs", o.Extras, MaxText), ("Payment terms", o.Terms, MaxText) })
            if (text?.Length > max) return $"{label}: up to {max} characters.";
        decimal?[] money = [o.PriceFrom, o.PriceTo, o.FirstPrice, o.MonthlyFrom, o.MonthlyTo, o.HourlyRate];
        if (money.Any(m => m < 0)) return "Prices cannot be negative.";
        if (money.Any(m => m > MaxMoney)) return "That price is too big.";
        if (o.HoursFrom is < 0 or > MaxHours || o.HoursTo is < 0 or > MaxHours) return $"Hours: from 0 to {MaxHours}.";
        if (o.PriceTo < o.PriceFrom || o.MonthlyTo < o.MonthlyFrom || o.HoursTo < o.HoursFrom) return "“To” must not be lower than “from”.";
        if (o.Days is < 0 or > 365) return "Days: from 0 to 365.";
        if (!Currencies.Contains(o.Currency)) return "Currency: ILS, USD or EUR.";
        if (o.Approved && money.All(m => m is null)) return "Set a price before approving it.";
        return null;
    }

    /// <summary>Writes down what changed since the item was loaded, one line per field. Call it before saving.</summary>
    public static void Track(AppDbContext db, ServiceOffer o, string author, bool byUser)
    {
        var entry = db.Entry(o);
        var at = DateTime.UtcNow; // one save, one time
        if (entry.State == Microsoft.EntityFrameworkCore.EntityState.Added)
        {
            Write(PriceChange.Added, null, Short(o));
            return;
        }
        foreach (var p in entry.Properties.Where(p => p.IsModified && p.Metadata.Name != nameof(ServiceOffer.SortOrder)))
            Write(p.Metadata.Name, Text(p.OriginalValue), Text(p.CurrentValue));

        void Write(string field, string? old, string? now) => db.PriceChanges.Add(new PriceChange
            { OfferId = o.Id, OfferName = o.Name, AuthorName = author, ByUser = byUser, Field = field, OldValue = old, NewValue = now, CreatedAt = at });
    }

    public static PriceChange Deleted(ServiceOffer o, string author) =>
        new() { OfferId = o.Id, OfferName = o.Name, AuthorName = author, ByUser = true, Field = PriceChange.Deleted, OldValue = Short(o) };

    /// <summary>The item in one line, so that a deleted one can be typed in again.</summary>
    private static string Short(ServiceOffer o)
    {
        var parts = new List<string?> { o.Category, o.Description };
        if (o.FirstPrice is not null) parts.Add($"first clients {MeetingPrep.Range(o.FirstPrice, o.FirstPrice, o.Currency)}");
        if (o.PriceFrom is not null || o.PriceTo is not null) parts.Add(MeetingPrep.Range(o.PriceFrom, o.PriceTo, o.Currency));
        if (o.MonthlyFrom is not null || o.MonthlyTo is not null) parts.Add($"{MeetingPrep.Range(o.MonthlyFrom, o.MonthlyTo, o.Currency)} a month");
        if (o.HourlyRate is not null) parts.Add($"{MeetingPrep.Range(o.HourlyRate, o.HourlyRate, o.Currency)} an hour");
        if (o.HoursFrom is not null || o.HoursTo is not null) parts.Add(MeetingPrep.Range(o.HoursFrom, o.HoursTo, "hours"));
        if (o.Days is not null) parts.Add($"{o.Days} days");
        parts.Add(o.Extras);
        parts.Add(o.Terms);
        parts.Add(o.Approved ? "approved" : "draft");
        return string.Join("; ", parts.Where(p => p is not null));
    }

    private static string? Text(object? value) => value switch
    {
        null or "" => null,
        bool b => b ? "yes" : "no",
        decimal d => d.ToString("0.##", CultureInfo.InvariantCulture),
        _ => value.ToString(),
    };

    private static string? Tidy(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
