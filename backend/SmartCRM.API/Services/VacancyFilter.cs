using SmartCRM.Core.Entities;

namespace SmartCRM.API.Services;

public enum VacancyStage { Found, Applied, Archive }
public enum VacancySort { Newest, BestFit, Pay }

/// <summary>What the user chose above the list, as on a job board. Empty = any.</summary>
public sealed record VacancyFilter
{
    public string? Words { get; init; }
    public List<string> Sources { get; init; } = [];
    public List<WorkFormat> Formats { get; init; } = [];
    public List<EmploymentKind> Employment { get; init; } = [];
    public List<FitGroup> Groups { get; init; } = [];
    /// <summary>Only the short list: see <see cref="Fit.Recommended"/>. Means something only among the found ones.</summary>
    public bool Recommended { get; init; }
    public string? City { get; init; }
    /// <summary>Published, or come when the date is not stated, within this many days.</summary>
    public int? Days { get; init; }
    public decimal? PayFrom { get; init; }
    public string Currency { get; init; } = "ILS";
    public PayPeriod Per { get; init; } = PayPeriod.Month;
    /// <summary>The years of experience asked are not more than this.</summary>
    public decimal? ExperienceMax { get; init; }
    /// <summary>Compared with the profile: its free hours, languages and country.</summary>
    public bool MyHours { get; init; }
    public bool MyLanguages { get; init; }
    public bool MyCountry { get; init; }
    /// <summary>Also vacancies that do not state what is filtered by: most state little.</summary>
    public bool Unstated { get; init; } = true;
    public VacancySort Sort { get; init; }

    public static VacancyStage StageOf(Vacancy v) => v.Status switch
    {
        VacancyStatus.New or VacancyStatus.Considering => v.Facts.Closed ? VacancyStage.Archive : VacancyStage.Found,
        VacancyStatus.Accepted or VacancyStatus.Refused or VacancyStatus.Skipped => VacancyStage.Archive,
        _ => VacancyStage.Applied,
    };

    public static DateOnly Day(Vacancy v) => v.Facts.PostedOn ?? DateOnly.FromDateTime(v.CreatedAt);

    /// <summary>Everything except <see cref="Groups"/> and <see cref="Recommended"/>, which need the comparison with the profiles.</summary>
    /// <param name="mine">Whose hours, languages and country are meant; null = nobody's, and these three do nothing.</param>
    public Func<Vacancy, bool> Matcher(JobCriteria? mine, DateTime nowUtc)
    {
        var words = (Words ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var city = City?.Trim() is { Length: > 0 } c ? c : null;
        var since = Days is { } days ? DateOnly.FromDateTime(nowUtc).AddDays(-days) : (DateOnly?)null;
        // The comparison with a profile answers yes, no or "not stated" for each of these
        var asked = new JobCriteria
        {
            Formats = Formats, Employment = Employment, SalaryMin = PayFrom, SalaryCurrency = Currency, SalaryPer = Per, ExperienceYears = ExperienceMax,
            TimeZone = mine?.TimeZone ?? "Asia/Jerusalem", Country = mine?.Country ?? "", Free = MyHours && mine is not null ? mine.Free : [], Languages = MyLanguages && mine is not null ? mine.Languages : [],
        };
        var used = new List<JobCriterion>();
        if (Formats.Count > 0) used.Add(JobCriterion.Format);
        if (Employment.Count > 0) used.Add(JobCriterion.Employment);
        if (PayFrom is not null) used.Add(JobCriterion.Salary);
        if (ExperienceMax is not null) used.Add(JobCriterion.Experience);
        if (asked.Free.Count > 0) used.Add(JobCriterion.Schedule);
        if (asked.Languages.Count > 0) used.Add(JobCriterion.Languages);
        if (MyCountry && asked.Country.Length > 0) used.Add(JobCriterion.FromMyCountry);

        return v =>
        {
            var f = v.Facts;
            if (Sources.Count > 0 && !Sources.Contains(f.Source ?? "")) return false;
            if (since is { } from && Day(v) < from) return false;
            if (city is not null && !(f.City is null ? Unstated : f.City.Contains(city, StringComparison.OrdinalIgnoreCase))) return false;
            if (words.Length > 0)
            {
                var text = $"{f.Title}\n{f.Company}\n{f.Occupation}\n{f.Industry}\n{f.City}\n{f.Description}\n{f.Translation}\n{string.Join(' ', f.Skills ?? [])}";
                if (!words.All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase))) return false;
            }
            return used.All(k => JobFit.Check(k, f, asked, nowUtc)?.Answer switch { FitAnswer.No => false, FitAnswer.Unknown => Unstated, _ => true });
        };
    }
}
