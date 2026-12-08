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
/// marked down for job vacancies, for freelancers' own advertisements, for listings open to companies only
/// and where the client limits the worker's location.
/// </summary>
public static class LeadScorer
{
    public const int VacancyPenalty = 40;
    public const int CompaniesOnlyPenalty = 30;
    public const int UnknownBidsPoints = 10;
    public const int LocationLimitPenalty = 40;
    public const int ServiceAdPenalty = 40;
    /// <summary>A monthly pay is compared with the hourly minimum at full-time hours.</summary>
    public const int HoursPerMonth = 160;

    /// <summary>Search skills that say nothing about the stack in a job ad's text (every opening is "software development").</summary>
    private static readonly HashSet<string> GenericSkills = new(StringComparer.OrdinalIgnoreCase)
    {
        "software", "software architecture", "web", "web application", "website design", "frontend", "backend",
        "full stack", "automation", "api", "api integration", "database", "ai", "bot", "mobile app", "desktop application",
        "windows desktop", "mobile", "website", "design", "architecture", "integration",
    };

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

    /// <summary>
    /// Phrases of someone selling their own services ("We help small businesses…", "no hidden costs"),
    /// posted as a project. Such posts are not orders, and platforms take them down together with the bids.
    /// One alone proves nothing (a client may write "our services"); two together do.
    /// </summary>
    private static readonly string[] ServiceAdPhrases =
    [
        "we help", "i help", "we specialize", "i specialize", "we specialise", "i specialise",
        "our services", "my services", "our portfolio", "my portfolio", "hire me", "hire us", "contact me", "contact us",
        "free consultation", "free check", "free audit", "free quote", "no hidden costs", "no hidden fees",
        "your business", "your current", "your online presence", "get more customers", "get more clients", "more inquiries",
        // agencies looking for resellers: "contact us only if you already have ready clients"
        "ready clients", "looking for collaborators", "white label", "white-label",
    ];
    private const int ServiceAdPhrasesNeeded = 2;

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

        // Where the client wants the worker to be (not where the client is). Never dropped, so a misread phrase
        // loses no listing: a limit costs points and is named, an unclear one is a question
        var location = WorkerLocation.Check(p.WorkerRegions, $"{p.Title}\n{p.Description}");

        var skills = p.Skills.Where(s => c.Skills.Contains(s, StringComparer.OrdinalIgnoreCase)).ToList();
        // Job boards tag openings their own way, and emails carry no tags: a search skill named in the text counts as well
        if (p.IsJobAd || p.SkillsFromText)
            skills.AddRange(c.Skills.Where(s => !skills.Contains(s, StringComparer.OrdinalIgnoreCase)
                                                && SkillNames(s).Any(n => HasWord(text, n) || HasWord(tags, n))));
        var keywords = c.Keywords.Where(k => HasWord(text, k)).ToList();
        // An email gives only the start of the text: a listing the platform files under programming stays,
        // with no points for skills or keywords
        if (skills.Count == 0 && keywords.Count == 0 && !p.ProgrammingCategory) return Drop("no matching skill or keyword");

        var hourly = p.BudgetType.Equals("hourly", StringComparison.OrdinalIgnoreCase);
        var monthly = p.BudgetType.Equals("monthly", StringComparison.OrdinalIgnoreCase);
        var min = hourly ? c.MinHourlyUsd : monthly ? c.MinHourlyUsd * HoursPerMonth : c.MinBudgetUsd;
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
        if (skills.Count == 0 && keywords.Count == 0) reasons.Add("programming category; no skill or keyword in the text");
        if (p.BudgetUsd is { } budget)
        {
            score += budget >= 3 * min ? 15 : 10;
            reasons.Add(hourly ? $"up to ${budget:0}/h" : monthly ? $"up to ${budget:0}/month" : $"budget up to ${budget:0}");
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
        else
        {
            // Unknown competition: as many points as a listing with some bids, so a good opening can still reach an alert
            score += UnknownBidsPoints;
            reasons.Add("bids not shown");
        }
        if (p.IsJobAd) reasons.Add("contract job at a company");

        if (ageHours <= 3) { score += 10; reasons.Add("fresh"); }
        else if (ageHours <= 12) score += 5;

        if (LooksLikeVacancy(p.Title, text, p.IsJobAd))
        {
            score -= VacancyPenalty;
            reasons.Add($"looks like a job vacancy, not a project (−{VacancyPenalty})");
        }
        if (!p.IsJobAd && LooksLikeServiceAd(text))
        {
            score -= ServiceAdPenalty;
            reasons.Add($"reads like someone advertising their services, not a client's order (−{ServiceAdPenalty})");
        }
        if (location.Fit == LocationFit.Excluded)
        {
            score -= LocationLimitPenalty;
            reasons.Add($"client limits worker location: {location.Detail} (−{LocationLimitPenalty})");
        }
        else if (location.Fit == LocationFit.Unclear) reasons.Add($"location to clarify: {location.Detail}");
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

    /// <summary>
    /// A freelancer's own advertisement rather than an order: enough phrases of someone offering services.
    /// Not used on job boards, where a company describing itself ("We help teams…") is normal.
    /// </summary>
    public static bool LooksLikeServiceAd(string text) =>
        ServiceAdPhrases.Count(w => HasWord(text, w)) >= ServiceAdPhrasesNeeded;

    /// <summary>
    /// How a platform skill can be named in plain text: "C# Programming" as "c#", "React.js" as "react",
    /// "Web Development" not at all (too general). "Next.js" stays whole: "next" is an ordinary word.
    /// </summary>
    public static IEnumerable<string> SkillNames(string skill)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { skill.Trim() };
        foreach (var suffix in new[] { " programming", " development", " developer" })
            if (skill.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) names.Add(skill[..^suffix.Length].Trim());
        foreach (var n in names.ToList())
            foreach (var js in new[] { ".js", " js" })
                if (n.EndsWith(js, StringComparison.OrdinalIgnoreCase) && n.Length - js.Length >= 5) names.Add(n[..^js.Length]);
        return names.Where(n => n.Length > 1 && !GenericSkills.Contains(n));
    }

    /// <summary>Whole-word match, so "api" does not hit "rapid" and "access" does not hit "accessible".</summary>
    public static bool HasWord(string text, string word) =>
        word.Length > 0 && Regex.IsMatch(text, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(word)}(?![\p{{L}}\p{{N}}])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}
