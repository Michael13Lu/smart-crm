using Microsoft.EntityFrameworkCore;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Services;

/// <summary>What the characteristics with points say about one business.</summary>
/// <param name="Need">0–100: the points it has out of all it could have; null while none of them is checked.</param>
/// <param name="Checked">How many characteristics with points are checked, out of <paramref name="Total"/>.</param>
public record PointsResult(int? Need, int Earned, int Possible, int Checked, int Total, List<string> Reasons);

/// <summary>
/// Points for characteristics: the user says how much one weighs and which answers mean the business needs him.
/// The need of a business is counted here from what is checked, never typed in by a model. "Not checked" gives no points,
/// so how much is checked is always shown next to the need. Whether it can pay and is easy to reach stays separate
/// (<see cref="ProspectScorer"/>); the score puts the three together.
/// </summary>
public static class ProspectPoints
{
    /// <summary>The problem with a weight and its answers, or null. Weight 0 = no points.</summary>
    public static string? Check(TraitKind kind, IReadOnlyList<string> options, int weight, IEnumerable<string>? pointsFor, out List<string> clean)
    {
        clean = [];
        if (weight is < 0 or > ProspectTrait.MaxWeight) return $"The points are between 0 and {ProspectTrait.MaxWeight}.";
        if (weight == 0) return null;
        if (kind is not (TraitKind.YesNo or TraitKind.Choice))
            return "Only yes/no and a choice can give points: for a number, make a choice such as “1–3 / 4–10 / more”.";
        IReadOnlyList<string> answers = kind == TraitKind.YesNo ? ["yes", "no"] : options;
        var given = (pointsFor ?? []).Select(a => a?.Trim() ?? "").Where(a => a.Length > 0).ToList();
        if (given.FirstOrDefault(g => !answers.Contains(g, StringComparer.OrdinalIgnoreCase)) is { } unknown)
            return $"“{unknown}” is not one of the answers: {string.Join(", ", answers)}.";
        clean = answers.Where(a => given.Contains(a, StringComparer.OrdinalIgnoreCase)).ToList();
        if (clean.Count == 0) return "Say which answer gives the points.";
        if (clean.Count == answers.Count) return "If every answer gives the points, they say nothing: leave one out.";
        return null;
    }

    public static bool Gives(ProspectTrait t, string? value) =>
        t.Weight > 0 && value is not null && t.PointsFor.Contains(value, StringComparer.OrdinalIgnoreCase);

    /// <summary>Counts the points; null when none of these characteristics gives any.</summary>
    public static PointsResult? Count(IEnumerable<ProspectTrait> traits, IReadOnlyDictionary<Guid, string> values)
    {
        var weighted = traits.Where(t => t.Weight > 0).OrderByDescending(t => t.Weight).ThenBy(t => t.Name).ToList();
        if (weighted.Count == 0) return null;
        int earned = 0, done = 0, possible = weighted.Sum(t => t.Weight);
        var reasons = new List<string>();
        foreach (var t in weighted)
        {
            if (!values.TryGetValue(t.Id, out var value)) continue;
            done++;
            if (!Gives(t, value)) continue;
            earned += t.Weight;
            reasons.Add($"{t.Name}: {value} (+{t.Weight})");
        }
        reasons.Add($"{earned} of {possible} points, {done} of {weighted.Count} checked");
        int? need = done == 0 ? null : (int)Math.Round(earned * 100.0 / possible, MidpointRounding.AwayFromZero);
        return new(need, earned, possible, done, weighted.Count, reasons);
    }

    /// <summary>The points of these businesses; one without characteristics that give points is not in the answer.</summary>
    public static async Task<Dictionary<Guid, PointsResult>> ForAsync(AppDbContext db, IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
    {
        var result = new Dictionary<Guid, PointsResult>();
        if (ids.Count == 0) return result;
        var traits = await db.ProspectTraits.AsNoTracking().Where(t => t.Weight > 0).ToListAsync(ct);
        if (traits.Count == 0) return result;
        var groups = await db.Prospects.AsNoTracking().Where(p => ids.Contains(p.Id)).Select(p => new { p.Id, p.GroupId }).ToListAsync(ct);
        var values = (await db.ProspectTraitValues.AsNoTracking().Where(v => ids.Contains(v.ProspectId) && v.Trait!.Weight > 0)
            .Select(v => new { v.ProspectId, v.TraitId, v.Value }).ToListAsync(ct)).ToLookup(v => v.ProspectId);
        foreach (var p in groups)
        {
            var mine = ProspectTraitRules.For(traits.AsQueryable(), p.Id, p.GroupId);
            if (Count(mine, values[p.Id].ToDictionary(v => v.TraitId, v => v.Value)) is { } points) result[p.Id] = points;
        }
        return result;
    }

    /// <summary>Whether the need of such a business is counted from points (even if nothing is checked yet).</summary>
    public static Task<bool> AppliesAsync(AppDbContext db, Guid prospectId, Guid? groupId, CancellationToken ct) =>
        ProspectTraitRules.For(db.ProspectTraits.AsNoTracking(), prospectId, groupId).AnyAsync(t => t.Weight > 0, ct);

    /// <summary>
    /// Brings the stored scores of these businesses in step with their characteristics. Call it after saving whatever changed:
    /// a value, the points, the group, or what "can pay" and "easy to reach" come from. Without points the score set by hand returns.
    /// </summary>
    public static async Task RecalcAsync(AppDbContext db, IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
    {
        if (ids.Count == 0) return;
        var points = await ForAsync(db, ids, ct);
        // Most businesses have no points: only those that have or had them are loaded
        var having = points.Where(x => x.Value.Need is not null).Select(x => x.Key).ToList();
        var prospects = await db.Prospects.Include(p => p.Group)
            .Where(p => ids.Contains(p.Id) && (p.PointsNeed != null || having.Contains(p.Id))).ToListAsync(ct);
        if (prospects.Count == 0) return;
        foreach (var p in prospects)
        {
            p.PointsNeed = points.GetValueOrDefault(p.Id)?.Need;
            p.Score = p.PointsNeed is null ? p.ScoreByHand : ProspectScorer.WithPoints(p, p.PointsNeed.Value);
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>The businesses a characteristic belongs to.</summary>
    public static Task<List<Guid>> BusinessesOfAsync(AppDbContext db, ProspectTrait t, CancellationToken ct) =>
        db.Prospects.AsNoTracking()
            .Where(p => t.ProspectId != null ? p.Id == t.ProspectId : t.GroupId == null || p.GroupId == t.GroupId)
            .Select(p => p.Id).ToListAsync(ct);
}
