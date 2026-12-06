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
/// scored for matching skills and keywords, budget, few bids (where the platform shows them) and freshness;
/// marked down for job vacancies and for listings open to companies only.
/// </summary>
public static class LeadScorer
{
    public const int VacancyPenalty = 40;
    public const int CompaniesOnlyPenalty = 30;

    /// <summary>Role names in a title that point to a job opening rather than a project.</summary>
    private static readonly string[] VacancyTitles =
    [
        // sales
        "sales representative", "sales rep", "sales executive", "sales manager", "account manager",
        "sales agent", "sales associate", "sales closer", "high ticket closer", "appointment setter", "cold caller",
        "sales development representative", "business development representative", "business development manager",
        "brand ambassador", "real estate agent", "insurance agent",
        // assistants and office
        "executive assistant", "personal assistant", "virtual assistant", "administrative assistant",
        "office assistant", "office manager", "operations assistant", "operations manager", "project coordinator",
        "bookkeeper", "accountant", "dispatcher",
        // support
        "customer support", "customer service", "support representative", "support agent", "call center",
        "telecaller", "receptionist", "chat agent", "chat support", "live chat agent", "help desk agent",
        "customer success manager", "technical support agent",
        // people and marketing roles
        "recruiter", "talent acquisition", "hr manager", "hr assistant", "social media manager", "community manager",
        "marketing manager", "content moderator", "data scientists",
    ];

    /// <summary>
    /// Words of a software task. A role name in a title without any of them ("Hindi Customer Support
    /// Representative") is a job opening by itself; with one ("Customer Support Chatbot") it is a project.
    /// </summary>
    private static readonly string[] DevTitleWords =
    [
        "build", "develop", "developer", "development", "app", "application", "website", "web", "site",
        "software", "system", "platform", "crm", "erp", "dashboard", "api", "integration", "bot", "chatbot",
        "ai", "automation", "automate", "script", "plugin", "database", "code", "programmer", "saas", "mvp",
        "portal", "tool", "extension",
    ];

    /// <summary>
    /// Headings and phrases of a job ad. One alone proves nothing; three together do.
    /// Not "resume", "CV" or "salary": a job-board project mentions those too.
    /// </summary>
    private static readonly string[] VacancyMarkers =
    [
        "employment type", "full-time", "the role", "responsibilities", "qualifications",
        "who should apply", "years of professional experience",
    ];
    private const int VacancyMarkersNeeded = 3;

    private static readonly string[] CompaniesOnlyPhrases =
    [
        "software houses only", "software house only", "agencies only", "agency only", "companies only",
        "company only", "not individual freelancers", "no individual freelancers", "no freelancers",
    ];

    public static IReadOnlyList<string> Lines(string? text) =>
        (text ?? "").Split(['\n', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>
    /// <paramref name="rescoring"/>: the listing is already stored and is scored again with fresh numbers.
    /// Its age no longer drops it (it was young enough when found); it only loses the freshness points.
    /// </summary>
    public static LeadVerdict Evaluate(FeedProject p, LeadCriteria c, DateTime nowUtc, bool rescoring = false)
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
        if (p.BidCount > c.MaxBids) return Drop($"{p.BidCount} bids (max {c.MaxBids})"); // unknown never drops
        var ageHours = (nowUtc - p.PostedAt).TotalHours;
        if (!rescoring && ageHours > c.MaxAgeHours) return Drop($"posted {ageHours:0} h ago (max {c.MaxAgeHours})");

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

        // Being among the first bidders matters most: points for few bids, a growing penalty for crowds.
        // A job board does not show its count: no points either way.
        if (p.BidCount is { } bids)
        {
            var (bidPoints, bidText) = bids switch
            {
                <= 5 => (25, "very few bids"),
                <= 15 => (18, "few bids"),
                <= 25 => (10, "some bids"),
                <= 40 => (4, "many bids"),
                <= 80 => (-10, "too many bids"),
                <= 150 => (-25, "too many bids"),
                _ => (-40, "too many bids"),
            };
            score += bidPoints;
            reasons.Add(bidPoints < 0 ? $"{bidText} ({bids}, −{-bidPoints})" : $"{bidText} ({bids})");
        }
        else reasons.Add("bids not shown");
        if (p.IsJobAd) reasons.Add("contract job at a company");

        if (ageHours <= 3) { score += 10; reasons.Add("fresh"); }
        else if (ageHours <= 12) score += 5;

        if (LooksLikeVacancy(p.Title, text, p.IsJobAd))
        {
            score -= VacancyPenalty;
            reasons.Add($"looks like a job vacancy, not a project (−{VacancyPenalty})");
        }
        if (CompaniesOnlyPhrases.Any(w => HasWord(text, w)))
        {
            score -= CompaniesOnlyPenalty;
            reasons.Add($"companies only (−{CompaniesOnlyPenalty})");
        }

        return new LeadVerdict(true, Math.Clamp(score, 0, 100), reasons, null);

        static LeadVerdict Drop(string why) => new(false, 0, [], why);
    }

    /// <summary>
    /// A job ad: a role name in a title that names no software task, or enough vacancy phrases
    /// (a role name in the title counting as one of them).
    /// <paramref name="jobBoard"/>: every listing there reads like a job ad, so only the role in the title counts.
    /// </summary>
    public static bool LooksLikeVacancy(string title, string text, bool jobBoard = false)
    {
        var role = VacancyTitles.Any(r => HasWord(title, r));
        if (role && !DevTitleWords.Any(w => HasWord(title, w))) return true;
        if (jobBoard) return false;
        var hits = VacancyMarkers.Count(m => HasWord(text, m)) + (role ? 1 : 0);
        return hits >= VacancyMarkersNeeded;
    }

    /// <summary>Whole-word match, so "api" does not hit "rapid" and "access" does not hit "accessible".</summary>
    public static bool HasWord(string text, string word) =>
        word.Length > 0 && Regex.IsMatch(text, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(word)}(?![\p{{L}}\p{{N}}])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}
