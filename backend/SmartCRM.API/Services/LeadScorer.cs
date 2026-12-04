using System.Text.RegularExpressions;
using SmartCRM.Core.Entities;

namespace SmartCRM.API.Services;

/// <summary>The search settings as lists, ready for scoring.</summary>
public sealed record LeadCriteria(
    IReadOnlyList<string> Skills,
    IReadOnlyList<string> Keywords,
    IReadOnlyList<string> StopWords,
    decimal MinBudgetUsd,
    decimal MinHourlyUsd,
    int MaxBids,
    int MaxAgeHours)
{
    public static LeadCriteria From(LeadSearchSettings s) => new(
        LeadScorer.Lines(s.Skills), LeadScorer.Lines(s.Keywords), LeadScorer.Lines(s.StopWords),
        s.MinBudgetUsd, s.MinHourlyUsd, s.MaxBids, s.MaxAgeHours);
}

/// <summary>Kept: score 0–100 and why. Dropped: the reason it was dropped.</summary>
public sealed record LeadVerdict(bool Keep, int Score, IReadOnlyList<string> Reasons, string? DropReason);

/// <summary>
/// Decides whether a listing is worth showing and how good it looks. Plain rules, no AI:
/// dropped for stop words, no matching skill or keyword, too small a budget, too many bids or too old;
/// scored for matching skills and keywords, budget, few bids and freshness.
/// </summary>
public static class LeadScorer
{
    public static IReadOnlyList<string> Lines(string? text) =>
        (text ?? "").Split(['\n', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    public static LeadVerdict Evaluate(FeedProject p, LeadCriteria c, DateTime nowUtc)
    {
        var text = $" {p.Title} {p.Description} ".ToLowerInvariant();

        // Stop words hit the text and the platform's skill tags ("Data Entry", "Telemarketing")
        var tags = " " + string.Join(" | ", p.Skills).ToLowerInvariant() + " ";
        var stop = c.StopWords.FirstOrDefault(w => HasWord(text, w) || HasWord(tags, w));
        if (stop is not null) return Drop($"stop word \"{stop}\"");

        var skills = p.Skills.Where(s => c.Skills.Contains(s, StringComparer.OrdinalIgnoreCase)).ToList();
        var keywords = c.Keywords.Where(k => HasWord(text, k)).ToList();
        if (skills.Count == 0 && keywords.Count == 0) return Drop("no matching skill or keyword");

        var hourly = p.BudgetType.Equals("hourly", StringComparison.OrdinalIgnoreCase);
        var min = hourly ? c.MinHourlyUsd : c.MinBudgetUsd;
        if (p.BudgetUsd is { } usd && usd < min) return Drop($"budget ${usd:0} below ${min:0}");
        if (p.BidCount > c.MaxBids) return Drop($"{p.BidCount} bids (max {c.MaxBids})");
        var ageHours = (nowUtc - p.PostedAt).TotalHours;
        if (ageHours > c.MaxAgeHours) return Drop($"posted {ageHours:0} h ago (max {c.MaxAgeHours})");

        var score = 0;
        var reasons = new List<string>();

        if (skills.Count > 0)
        {
            score += Math.Min(36, 20 + 8 * (skills.Count - 1));
            reasons.Add("skills: " + string.Join(", ", skills));
        }
        if (keywords.Count > 0)
        {
            score += Math.Min(16, 8 * keywords.Count);
            reasons.Add("keywords: " + string.Join(", ", keywords));
        }
        if (p.BudgetUsd is { } budget)
        {
            score += budget >= 3 * min ? 15 : 10;
            reasons.Add(hourly ? $"up to ${budget:0}/h" : $"budget up to ${budget:0}");
        }

        var (bidPoints, bidText) = p.BidCount switch
        {
            <= 5 => (25, "very few bids"),
            <= 15 => (18, "few bids"),
            <= 25 => (10, "some bids"),
            _ => (4, "many bids"),
        };
        score += bidPoints;
        reasons.Add($"{bidText} ({p.BidCount})");

        if (ageHours <= 3) { score += 10; reasons.Add("fresh"); }
        else if (ageHours <= 12) score += 5;

        return new LeadVerdict(true, Math.Clamp(score, 0, 100), reasons, null);

        static LeadVerdict Drop(string why) => new(false, 0, [], why);
    }

    /// <summary>Whole-word match, so "api" does not hit "rapid" and "access" does not hit "accessible".</summary>
    public static bool HasWord(string text, string word) =>
        word.Length > 0 && Regex.IsMatch(text, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(word)}(?![\p{{L}}\p{{N}}])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}
