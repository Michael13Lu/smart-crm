using System.Globalization;
using SmartCRM.Core.Entities;

namespace SmartCRM.API.Services;

public enum FitAnswer { Yes, No, Unknown }
/// <summary>Fits: nothing required is broken or missing. Clarify: something required is not stated. No: something required is broken.</summary>
public enum FitGroup { Fits, Clarify, No }

public sealed record FitCheck(JobCriterion Criterion, CriterionLevel Level, FitAnswer Answer, string Detail);
/// <param name="Score">0–100: the weight of what is confirmed to match among all that matters; what is not stated gives nothing. Null: the profile asks for nothing.</param>
/// <param name="Known">0–100: how much of what matters the vacancy states at all.</param>
public sealed record Fit(Guid ProfileId, string ProfileName, FitGroup Group, int? Score, int Known, IReadOnlyList<FitCheck> Checks, string? Excluded);

/// <summary>Compares a vacancy with a search profile. Only stated facts count: what is not known is said to be unknown.</summary>
public static class JobFit
{
    /// <summary>Vacancies rarely mention these when there is nothing to mention, so silence alone does not send one to "clarify".</summary>
    private static readonly HashSet<JobCriterion> SilenceIsNormal = [JobCriterion.PaidAccess, JobCriterion.OfficeTraining, JobCriterion.Education, JobCriterion.Experience];

    public static Fit Evaluate(VacancyFacts v, JobProfile profile, DateTime nowUtc)
    {
        var c = profile.Criteria;
        var checks = new List<FitCheck>();
        int total = 0, matched = 0, known = 0;
        foreach (var criterion in Enum.GetValues<JobCriterion>())
        {
            var rule = c.Rules.GetValueOrDefault(criterion) ?? new CriterionRule();
            if (rule.Level == CriterionLevel.Ignore || Check(criterion, v, c, nowUtc) is not { } answer) continue;
            checks.Add(new FitCheck(criterion, rule.Level, answer.Answer, answer.Detail));
            total += rule.Weight;
            if (answer.Answer != FitAnswer.Unknown) known += rule.Weight;
            if (answer.Answer == FitAnswer.Yes) matched += rule.Weight;
        }
        var text = $"{v.Title}\n{v.Description}\n{v.Translation}\n{v.Requirements}\n{v.Occupation}";
        var excluded = c.ExcludeWords.FirstOrDefault(w => HasWord(text, w));
        var required = checks.Where(x => x.Level == CriterionLevel.Required).ToList();
        var group = excluded is not null || required.Any(x => x.Answer == FitAnswer.No) ? FitGroup.No
            : required.Any(x => x.Answer == FitAnswer.Unknown && !SilenceIsNormal.Contains(x.Criterion)) ? FitGroup.Clarify
            : FitGroup.Fits;
        return new Fit(profile.Id, profile.Name, group,
            total == 0 ? null : (int)Math.Round(100m * matched / total), total == 0 ? 0 : (int)Math.Round(100m * known / total), checks, excluded);
    }

    /// <summary>The profile the vacancy suits best.</summary>
    public static Fit? Best(VacancyFacts v, IEnumerable<JobProfile> profiles, DateTime nowUtc) =>
        profiles.Select(p => Evaluate(v, p, nowUtc)).OrderBy(f => f.Group).ThenByDescending(f => f.Score ?? 0).FirstOrDefault();

    /// <summary>Null when the profile says nothing about the criterion.</summary>
    public static (FitAnswer Answer, string Detail)? Check(JobCriterion criterion, VacancyFacts v, JobCriteria c, DateTime nowUtc)
    {
        switch (criterion)
        {
            case JobCriterion.Occupation: return Words(c.Occupations, $"{v.Title}\n{v.Occupation}", known: true);
            case JobCriterion.Industry: return Words(c.Industries, v.Industry, known: v.Industry is not null);
            case JobCriterion.Skills:
            {
                if (c.Skills.Count == 0) return null;
                var text = $"{v.Title}\n{v.Requirements}\n{v.Description}\n{string.Join('\n', v.Skills ?? [])}";
                var found = c.Skills.Where(s => HasWord(text, s)).ToList();
                if (found.Count > 0) return (FitAnswer.Yes, string.Join(", ", found));
                return v.Skills is null && v.Requirements is null && v.Description is null ? (FitAnswer.Unknown, "not stated") : (FitAnswer.No, "none of yours is named");
            }
            case JobCriterion.Employment: return OneOf(c.Employment, v.Employment);
            case JobCriterion.Contract: return OneOf(c.Contracts, v.Contract);
            case JobCriterion.Format: return OneOf(c.Formats, v.Format);
            case JobCriterion.EmployerCountry: return Words(c.EmployerCountries, v.EmployerCountry, known: v.EmployerCountry is not null);
            case JobCriterion.FromMyCountry:
                if (c.Country.Length == 0) return null;
                if (v.FromMyCountry is { } from) return from ? (FitAnswer.Yes, $"open to people in {c.Country}") : (FitAnswer.No, $"not open to people in {c.Country}");
                return Same(v.EmployerCountry, c.Country) ? (FitAnswer.Yes, $"the employer is in {c.Country}") : (FitAnswer.Unknown, $"not stated whether people in {c.Country} are taken");
            case JobCriterion.City:
                if (c.Cities.Count == 0) return null;
                if (v.Format == WorkFormat.Remote) return (FitAnswer.Yes, "remote");
                return Words(c.Cities, v.City, known: v.City is not null);
            case JobCriterion.Schedule: return Schedule(v, c, nowUtc);
            case JobCriterion.HoursPerWeek:
                if (c.HoursMin is null && c.HoursMax is null) return null;
                if (v.HoursPerWeek is not { } hours) return (FitAnswer.Unknown, "not stated");
                return (hours < c.HoursMin || hours > c.HoursMax ? FitAnswer.No : FitAnswer.Yes, $"{Num(hours)} h a week");
            case JobCriterion.Salary: return Salary(v, c);
            case JobCriterion.Languages: return Languages(v, c);
            case JobCriterion.Experience:
                if (c.ExperienceYears is not { } mine) return null;
                if (v.ExperienceYears is not { } asked) return (FitAnswer.Unknown, "not stated");
                return (asked <= mine ? FitAnswer.Yes : FitAnswer.No, $"{Num(asked)} years asked");
            case JobCriterion.Education:
                if (v.DegreeRequired is not { } degree) return (FitAnswer.Unknown, "not stated");
                return !degree ? (FitAnswer.Yes, "no degree needed") : (c.HasDegree ? FitAnswer.Yes : FitAnswer.No, "a degree is required");
            case JobCriterion.OfficeTraining:
                // Matters only to those who do not look for office work
                if (c.Formats.Count == 0 || c.Formats.Contains(WorkFormat.Office)) return null;
                if (v.OfficeTraining is not { } training) return (FitAnswer.Unknown, "not mentioned");
                return training ? (FitAnswer.No, "training in the office") : (FitAnswer.Yes, "no training in the office");
            case JobCriterion.PaidAccess:
                if (v.PaidAccess is not { } paid) return (FitAnswer.Unknown, "no payment mentioned");
                return paid ? (FitAnswer.No, "the applicant has to pay") : (FitAnswer.Yes, "free for the applicant");
            case JobCriterion.Age:
                if (c.MaxAgeDays is not { } max) return null;
                if (v.PostedOn is not { } posted) return (FitAnswer.Unknown, "date not stated");
                var age = Math.Max(0, DateOnly.FromDateTime(nowUtc).DayNumber - posted.DayNumber);
                return (age <= max ? FitAnswer.Yes : FitAnswer.No, age == 0 ? "posted today" : $"posted {age} days ago");
            default: throw new ArgumentOutOfRangeException(nameof(criterion), criterion, null);
        }
    }

    // ── Hours ─────────────────────────────────────────────────────

    /// <summary>
    /// Every shift must lie inside the user's free time, compared as moments in time: nights that end the next day and
    /// different time zones come out right. Clocks change on different dates, so half a year ahead is checked as well.
    /// </summary>
    private static (FitAnswer, string)? Schedule(VacancyFacts v, JobCriteria c, DateTime nowUtc)
    {
        if (c.Free.Count == 0) return null;
        if (v.FlexibleHours == true) return (FitAnswer.Yes, "flexible hours");
        if (Time(v.WorkFrom) is not { } from || Time(v.WorkTo) is not { } to) return (FitAnswer.Unknown, "working hours not stated");
        if (v.WorkDays is not { Count: > 0 } days) return (FitAnswer.Unknown, "working days not stated");
        if (Zone(v.WorkTimeZone ?? (Same(v.EmployerCountry, c.Country) ? c.TimeZone : null)) is not { } workZone) return (FitAnswer.Unknown, "time zone not stated");
        if (Zone(c.TimeZone) is not { } myZone) return (FitAnswer.Unknown, "your time zone is wrong");

        var today = DateOnly.FromDateTime(nowUtc);
        var now = Week(today); var later = Week(today.AddDays(182));
        if (now.Outside.Count == 0 && later.Outside.Count == 0) return (FitAnswer.Yes, $"{now.Hours} your time");
        if (now.Outside.Count > 0 && later.Outside.Count > 0) return (FitAnswer.No, $"{now.Hours} your time; you are not free: {string.Join(", ", now.Outside)}");
        return (FitAnswer.Unknown, $"fits only part of the year, as the clocks change: {now.Hours} your time now, {later.Hours} in half a year");

        (string Hours, List<string> Outside) Week(DateOnly start)
        {
            var free = Merge(Enumerable.Range(-2, 12).Select(start.AddDays)
                .SelectMany(d => c.Free.Where(f => f.Days.Contains(d.DayOfWeek)).Select(f => (F: Time(f.From), T: Time(f.To)))
                    .Where(x => x.F is not null && x.T is not null).Select(x => Span(d, x.F!.Value, x.T!.Value, myZone))));
            var outside = new List<string>(); var hours = "";
            foreach (var d in Enumerable.Range(0, 7).Select(start.AddDays).OrderBy(d => d.DayOfWeek).Where(d => days.Contains(d.DayOfWeek)))
            {
                var shift = Span(d, from, to, workZone);
                if (hours.Length == 0) hours = $"{Mine(shift.Start):HH:mm}–{Mine(shift.End):HH:mm}";
                if (!free.Any(f => f.Start <= shift.Start && shift.End <= f.End)) outside.Add(d.DayOfWeek.ToString()[..3]);
            }
            return (hours, outside);
        }
        DateTime Mine(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(utc, myZone);
    }

    private static (DateTime Start, DateTime End) Span(DateOnly day, TimeOnly from, TimeOnly to, TimeZoneInfo zone) =>
        (Utc(day, from, zone), Utc(to <= from ? day.AddDays(1) : day, to, zone));

    public static DateTime Utc(DateOnly day, TimeOnly time, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(time);
        // An hour the clocks jump over in spring
        if (zone.IsInvalidTime(local)) local = local.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(local, zone);
    }

    private static List<(DateTime Start, DateTime End)> Merge(IEnumerable<(DateTime Start, DateTime End)> spans)
    {
        var merged = new List<(DateTime Start, DateTime End)>();
        foreach (var s in spans.OrderBy(x => x.Start))
            if (merged.Count > 0 && s.Start <= merged[^1].End) merged[^1] = (merged[^1].Start, s.End > merged[^1].End ? s.End : merged[^1].End);
            else merged.Add(s);
        return merged;
    }

    public static TimeOnly? Time(string? text) =>
        TimeOnly.TryParseExact(text, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null;

    public static TimeZoneInfo? Zone(string? id) => id is not null && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var z) ? z : null;

    // ── Pay and languages ─────────────────────────────────────────

    private static (FitAnswer, string)? Salary(VacancyFacts v, JobCriteria c)
    {
        if (c.SalaryMin is not { } min) return null;
        if ((v.SalaryTo ?? v.SalaryFrom) is not { } top) return (FitAnswer.Unknown, "not stated");
        if (v.Currency is null || v.SalaryPer is not { } per) return (FitAnswer.Unknown, $"{Num(top)}: currency or period not stated");
        if (!Same(v.Currency, c.SalaryCurrency)) return (FitAnswer.Unknown, $"up to {Num(top)} {v.Currency}: compare it with {Num(min)} {c.SalaryCurrency} yourself");
        // Compared per month; without the hours of the week a full-time week is assumed, and that is said
        var guess = v.HoursPerWeek is null && per != c.SalaryPer && (per == PayPeriod.Hour || c.SalaryPer == PayPeriod.Hour);
        var month = (v.HoursPerWeek ?? 40) * 52 / 12;
        return (PerMonth(top, per) >= PerMonth(min, c.SalaryPer) ? FitAnswer.Yes : FitAnswer.No,
            $"up to {Num(top)} {v.Currency} {Per(per)}, you want {Num(min)} {Per(c.SalaryPer)}{(guess ? " (counted as 40 h a week)" : "")}");

        decimal PerMonth(decimal amount, PayPeriod period) => period switch { PayPeriod.Hour => Math.Round(amount * month, 2), PayPeriod.Year => Math.Round(amount / 12, 2), _ => amount };
    }

    private static (FitAnswer, string)? Languages(VacancyFacts v, JobCriteria c)
    {
        if (c.Languages.Count == 0) return null;
        if (v.Languages is null) return (FitAnswer.Unknown, "not stated");
        var no = new List<string>(); var unknown = new List<string>();
        foreach (var need in v.Languages)
        {
            var mine = c.Languages.FirstOrDefault(l => Same(l.Language, need.Language));
            Compare(need.Written, mine?.Written, "written"); Compare(need.Spoken, mine?.Spoken, "spoken");
            void Compare(LanguageLevel? asked, LanguageLevel? have, string kind)
            {
                if (asked is null) unknown.Add($"{kind} {need.Language}");
                else if (asked > (have ?? LanguageLevel.None)) no.Add($"{kind} {need.Language}: {asked}");
            }
        }
        return no.Count > 0 ? (FitAnswer.No, "above yours: " + string.Join(", ", no))
            : unknown.Count > 0 ? (FitAnswer.Unknown, "level not stated: " + string.Join(", ", unknown))
            : (FitAnswer.Yes, v.Languages.Count == 0 ? "none asked" : string.Join(", ", v.Languages.Select(l => l.Language)));
    }

    // ── Small things ──────────────────────────────────────────────

    private static (FitAnswer, string)? OneOf<T>(List<T> wanted, T? stated) where T : struct, Enum =>
        wanted.Count == 0 ? null : stated is not { } s ? (FitAnswer.Unknown, "not stated") : (wanted.Contains(s) ? FitAnswer.Yes : FitAnswer.No, Spaced(s.ToString()));

    private static (FitAnswer, string)? Words(List<string> wanted, string? text, bool known) =>
        wanted.Count == 0 ? null : !known ? (FitAnswer.Unknown, "not stated")
        : wanted.FirstOrDefault(w => HasWord(text!, w)) is { } found ? (FitAnswer.Yes, found) : (FitAnswer.No, "not one of yours");

    /// <summary>The word stands on its own: "java" is not in "javascript", "c#" and ".net" are found.</summary>
    public static bool HasWord(string text, string word)
    {
        for (var i = text.IndexOf(word, StringComparison.OrdinalIgnoreCase); i >= 0 && word.Length > 0; i = text.IndexOf(word, i + 1, StringComparison.OrdinalIgnoreCase))
        {
            var end = i + word.Length;
            if ((i == 0 || !char.IsLetterOrDigit(text[i - 1]) || !char.IsLetterOrDigit(word[0]))
                && (end == text.Length || !char.IsLetterOrDigit(text[end]) || !char.IsLetterOrDigit(word[^1]))) return true;
        }
        return false;
    }

    private static bool Same(string? a, string? b) => a is not null && string.Equals(a.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);
    private static string Num(decimal d) => d.ToString("#,0.##", CultureInfo.InvariantCulture);
    private static string Per(PayPeriod p) => p switch { PayPeriod.Hour => "an hour", PayPeriod.Month => "a month", _ => "a year" };
    private static string Spaced(string name) => string.Concat(name.Select((ch, i) => i > 0 && char.IsUpper(ch) ? " " + char.ToLowerInvariant(ch) : ch.ToString()));
}
