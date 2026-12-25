using SmartCRM.Core.Entities;

namespace SmartCRM.API.Services;

/// <summary>One part of the score with the reasons behind it. Value null = not enough data to say.</summary>
public record ScorePart(int? Value, List<string> Reasons);

/// <summary>A suggested score: three parts and the total, each with reasons. The user can accept or change it.</summary>
public record ScoreSuggestion(int? Score, ScorePart Need, ScorePart Value, ScorePart Reach);

/// <summary>
/// How promising a business is, 0–100, from three separate questions instead of one guess:
/// do they need what I do, can they pay for it, can I reach the person who decides.
/// The total is a weighted mean (need counts most). It is only a suggestion: compare it with who really replies.
/// </summary>
public static class ProspectScorer
{
    public const int NeedWeight = 50, ValueWeight = 30, ReachWeight = 20;

    /// <summary>The total from the three parts, or null while any part is missing.</summary>
    public static int? Total(int? need, int? value, int? reach) =>
        need is { } n && value is { } v && reach is { } r
            ? (int)Math.Round((n * NeedWeight + v * ValueWeight + r * ReachWeight) / 100.0, MidpointRounding.AwayFromZero)
            : null;

    /// <summary>The score of a business whose need is counted from points: value and reach as set by hand, else worked out from its card.</summary>
    public static int WithPoints(Prospect p, int need) => Total(need, ValueOf(p), ReachOf(p))!.Value;

    public static int ValueOf(Prospect p) => p.ScoreValue ?? Value(p).Value!.Value;
    public static int ReachOf(Prospect p) => p.ScoreReach ?? Reach(p).Value!.Value;

    /// <summary>Load <see cref="Prospect.Group"/> first. With points that say something, they are the need instead of the site check.</summary>
    public static ScoreSuggestion Suggest(Prospect p, DateTime nowUtc, PointsResult? points = null)
    {
        var need = points?.Need is { } n ? new ScorePart(n, points.Reasons) : Need(p, nowUtc);
        var value = Value(p);
        var reach = Reach(p);
        return new ScoreSuggestion(Total(need.Value, value.Value, reach.Value), need, value, reach);
    }

    private static ScorePart Need(Prospect p, DateTime nowUtc)
    {
        var reasons = new List<string>();
        if (string.IsNullOrWhiteSpace(p.Website))
        {
            if (p.WebsiteState == WebsiteState.NotFound)
            {
                reasons.Add("No website" + (p.WebsiteSearchNote is { } where ? $" (looked: {where})" : ""));
                if (p.SocialUrl is not null) reasons.Add("Only a social page");
                return new(90, reasons);
            }
            reasons.Add("Nobody has looked for a website yet: look, then tick “No website” or add the address");
            return new(null, reasons);
        }
        if (p.AuditedAt is null)
        {
            reasons.Add("The site is not checked yet: press “Check site”");
            return new(null, reasons);
        }

        var findings = ProspectMessages.Findings(p, nowUtc);
        if (findings.Contains(ProspectFinding.Unreachable)) return new(85, ["The site does not open"]);
        var score = 20;
        reasons.Add("Has a working site");
        foreach (var (finding, points, text) in new (ProspectFinding, int, string)[]
        {
            (ProspectFinding.NoBooking, 30, "No online booking, and clients of this kind book appointments"),
            (ProspectFinding.NotMobile, 25, "The site is not made for phones"),
            (ProspectFinding.Outdated, 15, $"Not updated for years (© {p.CopyrightYear})"),
            (ProspectFinding.NoHttps, 10, "No HTTPS"),
            (ProspectFinding.NoWhatsApp, 10, "No WhatsApp button"),
            (ProspectFinding.NoContactForm, 5, "No contact form"),
        })
        {
            if (!findings.Contains(finding)) continue;
            score += points;
            reasons.Add($"{text} (+{points})");
        }
        if (findings.Count == 0) reasons.Add("The check found nothing missing");
        return new(Math.Min(score, 95), reasons);
    }

    private static ScorePart Value(Prospect p)
    {
        var reasons = new List<string>();
        int score;
        if (p.Group?.TypicalValue is { } typical)
        {
            score = typical;
            reasons.Add($"{p.Group.Name}: typical value {typical} (set in Groups)");
        }
        else
        {
            score = 50;
            reasons.Add(p.Group is null ? "No group: kind of business unknown (50)" : $"{p.Group.Name}: no typical value set in Groups (50)");
        }

        switch (p.ReviewCount)
        {
            case null: reasons.Add("Number of reviews unknown"); break;
            case >= 500: score += 15; reasons.Add($"{p.ReviewCount} reviews: a very busy business (+15)"); break;
            case >= 100: score += 10; reasons.Add($"{p.ReviewCount} reviews: a busy business (+10)"); break;
            case >= 30: reasons.Add($"{p.ReviewCount} reviews"); break;
            default: score -= 15; reasons.Add($"Only {p.ReviewCount} reviews: small or new (−15)"); break;
        }
        if (p.Rating is { } r && r < 4.0m) { score -= 5; reasons.Add($"Rating {r}: unhappy clients may mean other priorities (−5)"); }
        return new(Math.Clamp(score, 0, 100), reasons);
    }

    private static ScorePart Reach(Prospect p)
    {
        var reasons = new List<string>();
        var score = 20;
        var digits = new string((p.Phone ?? "").Where(char.IsDigit).ToArray());
        if (digits.StartsWith("972")) digits = "0" + digits[3..];
        if (digits.StartsWith("05")) { score += 40; reasons.Add("A mobile number: likely the owner (+40)"); }
        else if (digits.Length >= 9) { score += 20; reasons.Add("A landline: a receptionist may answer (+20)"); }
        else reasons.Add("No phone number");
        if (!string.IsNullOrWhiteSpace(p.ContactPerson)) { score += 15; reasons.Add($"A contact person: {p.ContactPerson} (+15)"); }
        if (!string.IsNullOrWhiteSpace(p.Email)) { score += 5; reasons.Add("An email address (+5)"); }
        if (!string.IsNullOrWhiteSpace(p.SocialUrl)) { score += 5; reasons.Add("A social page to write to (+5)"); }
        if (p.Language == "ru") { score += 15; reasons.Add("Russian-speaking: a common language (+15)"); }
        return new(Math.Clamp(score, 0, 100), reasons);
    }
}
