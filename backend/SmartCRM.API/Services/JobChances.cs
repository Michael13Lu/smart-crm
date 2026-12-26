using System.Text.RegularExpressions;
using SmartCRM.Core.Entities;

namespace SmartCRM.API.Services;

/// <summary>The level of a post by the words of its title. In the text the same words are about other people: "you report to the manager".</summary>
public static partial class JobLevels
{
    /// <summary>Empty when the title names no level.</summary>
    public static List<JobLevel> Of(string title)
    {
        var levels = new List<JobLevel>();
        if (Junior().IsMatch(title)) levels.Add(JobLevel.Junior);
        if (Senior().IsMatch(title)) levels.Add(JobLevel.Senior);
        // An account manager and a bookkeeper (in Hebrew "manager of accounts") manage nobody
        if (Manager().IsMatch(NotManager().Replace(title, " "))) levels.Add(JobLevel.Manager);
        return levels;
    }

    [GeneratedRegex(@"\b(junior|jr|intern|internship|trainee|graduate|entry[ -]level|no experience)\b|ג['׳]?וניור|מתחילים|ללא ני?סיון|סטודנט|\bмладший|\bстаж[её]р|без опыта", RegexOptions.IgnoreCase)]
    private static partial Regex Junior();
    [GeneratedRegex(@"\b(senior|sr|principal|architect|team lead|tech lead)\b|\blead\b(?! (gen|generation|qualif\w*|research\w*|list|capture))|\bstaff\s+(\w+\s+){0,3}(engineer|developer|designer|scientist|architect|programmer|analyst|manager)\b|\bבכירה?\b|סניור|\bстарший|\bведущий", RegexOptions.IgnoreCase)]
    private static partial Regex Senior();
    [GeneratedRegex(@"\b(managers?|head of|director|vp|vice president|chief|c[etfo]o|supervisor|superintendent|team leader)\b|\bמנהלת?\b|\bמנהלי (חנו|סני|צוו|מוקד|מכירות|פרויקט)|\bסמנכ[""״]?ל|\bמנכ[""״]?ל|ראש צוות|ראשת צוות|\bאחמ[""״]?שי?ת?\b|\bруководитель|\bдиректор|\bначальник", RegexOptions.IgnoreCase)]
    private static partial Regex Manager();
    [GeneratedRegex(@"\b(account|community|social media|content|office|case)\s+managers?\b|\bמנהלת?([/.]ת)?\s+(חשבונות|לקוחות|קהיל\w*|תוכן|משרד|סושיאל|מדיה|תיק\w*|קשרי)", RegexOptions.IgnoreCase)]
    private static partial Regex NotManager();
}

/// <summary>Why this user in particular may get the job, where many others apply as well.</summary>
public static class JobChances
{
    public static List<ChanceKind> Of(VacancyFacts v, JobCriteria c, IReadOnlyList<FitCheck> checks)
    {
        // Compared anew where the profile lets it not matter
        return [.. c.Chances.Distinct().Order().Where(Has)];

        bool Has(ChanceKind kind) => kind switch
        {
            ChanceKind.MyLanguage => c.Languages.Any(l => (l.Written == LanguageLevel.Native || l.Spoken == LanguageLevel.Native) && Rare(l.Language) && (Asked(l.Language) || WrittenIn(l.Language))),
            ChanceKind.Training => v.Training == true,
            ChanceKind.NoExperience => v.ExperienceYears == 0 || v.ExperienceOptional == true || JobLevels.Of(v.Title).Contains(JobLevel.Junior),
            ChanceKind.Writing => v.Channels is { Count: > 0 } channels && !channels.Any(JobFit.Aloud),
            // "Flexible hours" suit everybody, a shift in his evening does not
            ChanceKind.MyHours => v.WorkFrom is not null && v.FlexibleHours != true && checks.Any(x => x.Criterion == JobCriterion.Schedule && x.Answer == FitAnswer.Yes),
            ChanceKind.MyField => v.ExperienceYears > 0 && v.ExperienceIn is not null && c.Experience.Count > 0 && JobFit.Check(JobCriterion.Experience, v, c, default)?.Answer == FitAnswer.Yes,
            _ => false,
        };
        bool Asked(string language) => v.Languages?.Any(l => JobFit.Same(l.Language, language)) == true;
        bool WrittenIn(string language)
        {
            var text = $"{v.Title}\n{v.Description}";
            var letters = text.Count(char.IsLetter);
            return letters > 0 && 2 * (language.Trim().ToLowerInvariant() switch
            {
                "hebrew" => text.Count(x => x is >= 'א' and <= 'ת'), "russian" => text.Count(x => x is >= 'а' and <= 'я' or >= 'А' and <= 'Я'), _ => 0,
            }) > letters;
        }
    }

    /// <summary>English sets nobody apart.</summary>
    private static bool Rare(string language) => !JobFit.Same(language, "English");
}
