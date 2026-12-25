using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Services;

/// <summary>One characteristic as one business has it: null Value = not checked yet.</summary>
/// <param name="Points">The points it gives this business; null = not checked, or it gives none to anyone.</param>
/// <param name="ByAssistant">An AI assistant marked it and no person has confirmed it yet; Source says where it saw it.</param>
public record BusinessTraitDto(Guid TraitId, string Name, string Kind, List<string> Options, string Scope, string? GroupName,
    string? Value, DateTime? UpdatedAt, string? UpdatedBy, bool ByAssistant = false, string? Source = null,
    int Weight = 0, List<string>? PointsFor = null, int? Points = null);

/// <summary>
/// The rules of the user's characteristics, shared by the site and the MCP tools: who has a characteristic (all businesses,
/// one group, or one business), what a valid value is, that two characteristics one business has never share a name,
/// and the filter "who has it / who does not / who is not checked yet".
/// </summary>
public static class ProspectTraitRules
{
    public const int MaxTraits = 300;
    public const string NotChecked = "not_checked";
    public const string Checked = "checked";
    public static readonly string[] KindNames = ["yes_no", "number", "text", "choice"];

    public static string KindName(TraitKind k) => k switch
    {
        TraitKind.YesNo => "yes_no", TraitKind.Number => "number", TraitKind.Text => "text", _ => "choice",
    };

    public static TraitKind? ParseKind(string? s) => s?.Trim().ToLowerInvariant().Replace("_", "").Replace("-", "").Replace(" ", "") switch
    {
        "yesno" => TraitKind.YesNo, "number" => TraitKind.Number, "text" => TraitKind.Text, "choice" => TraitKind.Choice, _ => null,
    };

    public static string Scope(ProspectTrait t) => t.ProspectId is not null ? "business" : t.GroupId is not null ? "group" : "all";

    /// <summary>The characteristics one business has: its own, its group's and those for all businesses.</summary>
    public static IQueryable<ProspectTrait> For(IQueryable<ProspectTrait> traits, Guid prospectId, Guid? groupId) =>
        traits.Where(t => t.ProspectId == prospectId || (t.ProspectId == null && (t.GroupId == null || t.GroupId == groupId)));

    /// <summary>Checks a new or renamed characteristic; returns the clean options in <paramref name="clean"/>.</summary>
    public static string? CheckDefinition(string? name, TraitKind kind, IEnumerable<string>? options, out List<string> clean)
    {
        clean = (options ?? []).Select(o => o?.Trim() ?? "").Where(o => o.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (string.IsNullOrWhiteSpace(name)) return "Give the characteristic a name.";
        if (name.Trim().Length > ProspectTrait.MaxName) return $"A name can be up to {ProspectTrait.MaxName} characters.";
        if (kind == TraitKind.Choice)
        {
            if (clean.Count < 2) return "A choice needs at least two options.";
            if (clean.Count > ProspectTrait.MaxOptions) return $"Up to {ProspectTrait.MaxOptions} options.";
            if (clean.Any(o => o.Length > ProspectTrait.MaxOption)) return $"An option can be up to {ProspectTrait.MaxOption} characters.";
            if (clean.Any(o => string.Equals(o, NotChecked, StringComparison.OrdinalIgnoreCase) || string.Equals(o, Checked, StringComparison.OrdinalIgnoreCase)))
                return $"\"{NotChecked}\" and \"{Checked}\" are kept for searching: pick other option names.";
        }
        else clean = [];
        return null;
    }

    /// <summary>
    /// Another characteristic with the same name that some business would have together with the new one
    /// (for all vs anything; the same group; the group of the business; the same business). Null when the name is free.
    /// </summary>
    public static async Task<ProspectTrait?> SameNameAsync(AppDbContext db, string name, Guid? groupId, Guid? prospectId, Guid? except, CancellationToken ct)
    {
        var lower = name.Trim().ToLower();
        var same = await db.ProspectTraits.AsNoTracking().Include(t => t.Prospect).Include(t => t.Group)
            .Where(t => t.Name.ToLower() == lower && t.Id != except).ToListAsync(ct);
        if (same.Count == 0) return null;
        Guid? businessGroup = prospectId is { } pid
            ? await db.Prospects.AsNoTracking().Where(p => p.Id == pid).Select(p => p.GroupId).FirstOrDefaultAsync(ct)
            : null;
        return same.FirstOrDefault(e =>
        {
            if ((e.GroupId is null && e.ProspectId is null) || (groupId is null && prospectId is null)) return true;
            if (e.ProspectId is null && prospectId is null) return e.GroupId == groupId;
            if (e.ProspectId is null) return e.GroupId == businessGroup;
            if (prospectId is null) return e.Prospect?.GroupId == groupId;
            return e.ProspectId == prospectId;
        });
    }

    /// <summary>The value as it is stored, or why it is not valid. Null or blank = not checked.</summary>
    public static (string? Value, string? Error) Normalize(ProspectTrait t, string? raw)
    {
        var s = raw?.Trim();
        if (string.IsNullOrEmpty(s)) return (null, null);
        switch (t.Kind)
        {
            case TraitKind.YesNo:
                return s.ToLowerInvariant() switch
                {
                    "yes" or "true" or "да" or "есть" or "כן" or "1" => ("yes", null),
                    "no" or "false" or "нет" or "לא" or "0" => ("no", null),
                    _ => (null, $"“{t.Name}” is yes or no."),
                };
            case TraitKind.Number:
                if (!decimal.TryParse(s.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var n) || Math.Abs(n) > 1_000_000_000_000m)
                    return (null, $"“{t.Name}” is a number.");
                return (n.ToString("0.##########", CultureInfo.InvariantCulture), null);
            case TraitKind.Choice:
                var option = t.Options.FirstOrDefault(o => string.Equals(o, s, StringComparison.OrdinalIgnoreCase));
                return option is null ? (null, $"“{t.Name}” is one of: {string.Join(", ", t.Options)}.") : (option, null);
            default:
                return s.Length > ProspectTraitValue.MaxValue
                    ? (null, $"“{t.Name}” can be up to {ProspectTraitValue.MaxValue} characters.")
                    : (s, null);
        }
    }

    /// <summary>
    /// Only the businesses that have one of these characteristics (same name, so no business has two of them) and,
    /// for it, are not checked yet, are checked, or have this value. Throws ArgumentException for a value none of them takes.
    /// </summary>
    public static IQueryable<Prospect> Filter(IQueryable<Prospect> query, IReadOnlyList<ProspectTrait> traits, string state)
    {
        var ids = traits.Select(t => t.Id).ToList();
        var all = traits.Any(t => t.GroupId is null && t.ProspectId is null);
        var groups = traits.Where(t => t.ProspectId is null && t.GroupId is not null).Select(t => t.GroupId!.Value).ToList();
        var own = traits.Where(t => t.ProspectId is not null).Select(t => t.ProspectId!.Value).ToList();
        if (!all) query = query.Where(p => (p.GroupId != null && groups.Contains(p.GroupId.Value)) || own.Contains(p.Id));

        var wanted = state.Trim();
        if (string.Equals(wanted, NotChecked, StringComparison.OrdinalIgnoreCase))
            return query.Where(p => !p.TraitValues.Any(v => ids.Contains(v.TraitId)));
        if (string.Equals(wanted, Checked, StringComparison.OrdinalIgnoreCase))
            return query.Where(p => p.TraitValues.Any(v => ids.Contains(v.TraitId)));
        var values = traits.Select(t => Normalize(t, wanted)).Where(x => x.Value is not null).Select(x => x.Value!.ToLower()).Distinct().ToList();
        if (values.Count == 0)
            throw new ArgumentException(traits.Select(t => Normalize(t, wanted).Error).FirstOrDefault(e => e is not null)
                                        ?? $"Use {NotChecked}, {Checked} or a value.");
        return query.Where(p => p.TraitValues.Any(v => ids.Contains(v.TraitId) && values.Contains(v.Value.ToLower())));
    }

    /// <summary>The characteristics of one business with what it has: its own last, then by order and name.</summary>
    public static async Task<List<BusinessTraitDto>> ForBusinessAsync(AppDbContext db, Guid prospectId, Guid? groupId, CancellationToken ct)
    {
        var traits = await For(db.ProspectTraits.AsNoTracking(), prospectId, groupId).Include(t => t.Group)
            .OrderBy(t => t.ProspectId != null).ThenBy(t => t.SortOrder).ThenBy(t => t.Name).ToListAsync(ct);
        var values = await db.ProspectTraitValues.AsNoTracking().Where(v => v.ProspectId == prospectId).ToDictionaryAsync(v => v.TraitId, ct);
        return traits.Select(t =>
        {
            var v = values.GetValueOrDefault(t.Id);
            return new BusinessTraitDto(t.Id, t.Name, KindName(t.Kind), t.Options, Scope(t), t.Group?.Name, v?.Value, v?.UpdatedAt, v?.UpdatedByName,
                v?.ByAssistant ?? false, v?.Source, t.Weight, t.PointsFor,
                t.Weight == 0 || v is null ? null : ProspectPoints.Gives(t, v.Value) ? t.Weight : 0);
        }).ToList();
    }

    /// <summary>
    /// Writes what a business has (null = not checked): one row per business and characteristic.
    /// A person setting the value an assistant marked confirms it (it is the person's now). Returns whether anything changed.
    /// </summary>
    public static async Task<bool> SetAsync(AppDbContext db, Guid prospectId, Guid traitId, string? value, string by, CancellationToken ct,
        bool byAssistant = false, string? source = null)
    {
        var row = await db.ProspectTraitValues.FirstOrDefaultAsync(v => v.ProspectId == prospectId && v.TraitId == traitId, ct);
        source = byAssistant && !string.IsNullOrWhiteSpace(source) ? Cut(source.Trim(), ProspectTraitValue.MaxSource) : null;
        if (value is null)
        {
            if (row is null) return false;
            db.ProspectTraitValues.Remove(row);
            return true;
        }
        if (row is null)
        {
            db.ProspectTraitValues.Add(new ProspectTraitValue
            {
                ProspectId = prospectId, TraitId = traitId, Value = value, UpdatedByName = Cut(by), ByAssistant = byAssistant, Source = source,
            });
            return true;
        }
        if (row.Value == value)
        {
            if (row.ByAssistant == byAssistant)
            {
                if (byAssistant && source is not null) row.Source = source; // seen again, maybe elsewhere
                return false;
            }
            // A person confirms what the assistant marked; an assistant never takes a person's value over
            if (byAssistant) return false;
        }
        row.Value = value;
        row.UpdatedByName = Cut(by);
        row.ByAssistant = byAssistant;
        row.Source = source;
        row.UpdatedAt = DateTime.UtcNow;
        return true;
    }

    private static string Cut(string s, int max = 100) => s.Length > max ? s[..max] : s;

    /// <summary>One writer of characteristics at a time, so two with the same name cannot be added at once.</summary>
    public static async Task<IDbContextTransaction> LockAsync(AppDbContext db, CancellationToken ct)
    {
        var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7340023)", ct);
        return tx;
    }
}
