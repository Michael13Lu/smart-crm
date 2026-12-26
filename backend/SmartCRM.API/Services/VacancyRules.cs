using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Services;

/// <summary>Checks and saving shared by the Find job page and the assistants' functions.</summary>
public static class VacancyRules
{
    public const int MaxTitle = 300;
    public const int MaxUrl = 1000;
    public const int MaxLong = 10_000;
    public const int MaxText = 2000;
    public const int MaxShort = 200;
    public const int MaxComment = 4000;
    public const int MaxList = 40;
    public const int MaxProfiles = 20;

    /// <summary>Trims the texts and turns empty ones into "not stated".</summary>
    public static VacancyFacts Clean(VacancyFacts f) => f with
    {
        Title = f.Title?.Trim() ?? "", Company = T(f.Company), Url = T(f.Url), Source = T(f.Source), Contacts = T(f.Contacts), Description = T(f.Description),
        Translation = T(f.Translation), Occupation = T(f.Occupation), Industry = T(f.Industry), Requirements = T(f.Requirements), Skills = f.Skills is null ? null : List(f.Skills),
        EmployerCountry = T(f.EmployerCountry), City = T(f.City), Schedule = T(f.Schedule), WorkDays = f.WorkDays is { Count: > 0 } d ? d.Distinct().Order().ToList() : null,
        WorkFrom = T(f.WorkFrom), WorkTo = T(f.WorkTo), WorkTimeZone = T(f.WorkTimeZone), Currency = T(f.Currency)?.ToUpperInvariant(),
        Languages = f.Languages?.Where(l => l is not null).Select(l => l with { Language = l.Language?.Trim() ?? "" }).ToList(),
        ExperienceIn = T(f.ExperienceIn), Channels = f.Channels is { Count: > 0 } ch ? ch.Distinct().Order().ToList() : null,
        Warnings = T(f.Warnings), Questions = T(f.Questions), NextStep = T(f.NextStep),
    };

    /// <summary>What is wrong with the facts, or null.</summary>
    public static string? Check(VacancyFacts f)
    {
        if (!FactsJson.CanStore(f)) return "One of the choices has an unknown value.";
        if (f.Title.Length == 0) return "Give the title of the vacancy.";
        if (f.Title.Length > MaxTitle) return $"The title can be up to {MaxTitle} characters.";
        if (f.Url is not null && (f.Url.Length > MaxUrl || !Uri.TryCreate(f.Url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")))
            return $"The link must start with http:// or https:// and be up to {MaxUrl} characters.";
        foreach (var (name, text) in new[] { ("description", f.Description), ("translation", f.Translation) })
            if (text?.Length > MaxLong) return $"The {name} can be up to {MaxLong} characters.";
        foreach (var (name, text) in new[] { ("requirements", f.Requirements), ("contacts", f.Contacts), ("schedule", f.Schedule), ("warnings", f.Warnings), ("questions", f.Questions) })
            if (text?.Length > MaxText) return $"The {name} can be up to {MaxText} characters.";
        foreach (var (name, text) in new[] { ("company", f.Company), ("source", f.Source), ("occupation", f.Occupation), ("industry", f.Industry), ("employerCountry", f.EmployerCountry), ("city", f.City), ("experienceIn", f.ExperienceIn), ("nextStep", f.NextStep) })
            if (text?.Length > MaxShort) return $"{name} can be up to {MaxShort} characters.";
        if (f.Skills is { } skills && ListProblem("skills", skills) is { } bad) return bad;
        foreach (var t in new[] { f.WorkFrom, f.WorkTo })
            if (t is not null && JobFit.Time(t) is null) return "Working hours are written as HH:mm, for example 17:00.";
        if (f.WorkTimeZone is not null && JobFit.Zone(f.WorkTimeZone) is null) return $"\"{f.WorkTimeZone}\" is not a time zone: write it like Asia/Jerusalem or America/New_York.";
        if (f.Currency is not null && (f.Currency.Length != 3 || !f.Currency.All(char.IsAsciiLetterUpper))) return "The currency is three letters, for example ILS.";
        if (f.SalaryFrom < 0 || f.SalaryTo < 0 || f.SalaryFrom > 100_000_000 || f.SalaryTo > 100_000_000) return "The salary is not a sensible amount.";
        if (f.SalaryFrom > f.SalaryTo) return "The salary \"from\" is above \"to\".";
        if (f.HoursPerWeek is <= 0 or > 168) return "Hours a week are from 1 to 168.";
        if (f.ExperienceYears is < 0 or > 60) return "Years of experience are from 0 to 60.";
        return LanguageProblem(f.Languages);
    }

    public static JobCriteria Clean(JobCriteria c) => c with
    {
        TimeZone = T(c.TimeZone) ?? "", Country = T(c.Country) ?? "", Notes = T(c.Notes), SalaryCurrency = T(c.SalaryCurrency)?.ToUpperInvariant() ?? "ILS",
        Free = (c.Free ?? []).Where(f => f is not null).Select(f => f with { Days = (f.Days ?? []).Distinct().Order().ToList(), From = f.From?.Trim() ?? "", To = f.To?.Trim() ?? "" }).ToList(),
        Occupations = List(c.Occupations), Industries = List(c.Industries), Skills = List(c.Skills), ExcludeWords = List(c.ExcludeWords),
        EmployerCountries = List(c.EmployerCountries), Cities = List(c.Cities), Employment = (c.Employment ?? []).Distinct().ToList(),
        Contracts = (c.Contracts ?? []).Distinct().ToList(), Formats = (c.Formats ?? []).Distinct().ToList(),
        Languages = (c.Languages ?? []).Where(l => l is not null).Select(l => l with { Language = l.Language?.Trim() ?? "" }).ToList(), Rules = c.Rules ?? [],
        Levels = (c.Levels ?? []).Distinct().Order().ToList(), Chances = (c.Chances ?? []).Distinct().Order().ToList(),
        Experience = (c.Experience ?? []).Where(e => e is not null).Select(e => e with { Field = e.Field?.Trim() ?? "" }).ToList(),
    };

    public static string? Check(string name, JobCriteria c)
    {
        if (!FactsJson.CanStore(c)) return "One of the choices has an unknown value.";
        if (name.Length is 0 or > 100) return "Name the profile, up to 100 characters.";
        if (JobFit.Zone(c.TimeZone) is null) return $"\"{c.TimeZone}\" is not a time zone: write it like Asia/Jerusalem.";
        if (c.Country.Length > 100) return "The country can be up to 100 characters.";
        if (c.Free.Count > MaxList) return $"At most {MaxList} lines of free time.";
        foreach (var f in c.Free)
        {
            if (f.Days.Count == 0) return "Choose the days for each line of free time.";
            if (JobFit.Time(f.From) is null || JobFit.Time(f.To) is null) return "Free time is written as HH:mm, for example 17:00.";
        }
        foreach (var (field, list) in new[] { ("professions", c.Occupations), ("industries", c.Industries), ("skills", c.Skills), ("words to exclude", c.ExcludeWords), ("employer countries", c.EmployerCountries), ("cities", c.Cities) })
            if (ListProblem(field, list) is { } bad) return bad;
        if (c.HoursMin is <= 0 or > 168 || c.HoursMax is <= 0 or > 168 || c.HoursMin > c.HoursMax) return "Hours a week are from 1 to 168, \"from\" not above \"to\".";
        if (c.SalaryMin is < 0 or > 100_000_000) return "The salary is not a sensible amount.";
        if (c.SalaryCurrency.Length != 3 || !c.SalaryCurrency.All(char.IsAsciiLetterUpper)) return "The currency is three letters, for example ILS.";
        if (c.ExperienceYears is < 0 or > 60) return "Years of experience are from 0 to 60.";
        if (c.Experience.Count > MaxList || c.Experience.Any(e => e.Field.Trim(',', ' ').Length is 0 || e.Field.Length > MaxShort || e.Years is < 0 or > 60))
            return $"Name each field of experience, up to {MaxShort} characters, with 0 to 60 years.";
        if (c.MaxAgeDays is < 1 or > 365) return "The age of a vacancy is from 1 to 365 days.";
        if (c.Notes?.Length > MaxText) return $"The notes can be up to {MaxText} characters.";
        if (c.Rules.Values.Any(r => r is null || r.Weight is < 1 or > 5)) return "A weight is from 1 to 5.";
        return LanguageProblem(c.Languages);
    }

    public const int MaxTimes = 6;
    public const int MaxKeepDays = 365;

    /// <summary>Only found, read by a model or seen closed: neither the user nor an assistant did anything with it since.</summary>
    public static readonly System.Linq.Expressions.Expression<Func<Vacancy, bool>> Untouched =
        v => !v.Events.Any(e => e.ByUser || (e.Kind != VacancyEventKind.Added && e.AuthorName != VacancySearch.Author && !e.AuthorName.StartsWith("AI, ")));

    public static JobSearchSettings Clean(JobSearchSettings s) => s with { Times = List(s.Times).Order().ToList(), Days = (s.Days ?? []).Distinct().Order().ToList(), Sources = List(s.Sources), WebQueries = List(s.WebQueries) };

    public static string? Check(JobSearchSettings s)
    {
        if (!FactsJson.CanStore(s)) return "One of the choices has an unknown value.";
        if (s.Times.Count is 0 or > MaxTimes || s.Times.Any(t => JobFit.Time(t) is null)) return $"Choose 1 to {MaxTimes} times for the search, written as HH:mm.";
        if (s.MaxNew is < 1 or > 50) return "The best new vacancies in one search: from 1 to 50.";
        if (s.Sources.FirstOrDefault(x => x != VacancySources.Mail && x != VacancySources.Web && VacancySources.All.All(v => v.Name != x)) is { } unknown) return $"There is no source \"{unknown}\".";
        if (s.WebQueries.Count > WebVacancies.MaxQueries || s.WebQueries.Any(q => q.Length > 200)) return $"At most {WebVacancies.MaxQueries} web searches, each up to 200 characters.";
        return null;
    }

    /// <summary>Texts from a source cut to what can be stored.</summary>
    public static VacancyFacts Shortened(VacancyFacts f) => f with
    {
        Title = Cut(f.Title, MaxTitle) ?? "", Company = Cut(f.Company, MaxShort), Description = Cut(f.Description, MaxLong), Occupation = Cut(f.Occupation, MaxShort),
        Currency = f.Currency is { Length: 3 } ? f.Currency : null,
    };
    private static string? Cut(string? s, int max) => s is null || s.Length <= max ? s : s[..(max - 1)] + "…";

    private static string? LanguageProblem(List<LanguageSkill>? list) =>
        list is null ? null : list.Count > MaxList ? $"At most {MaxList} languages." : list.Any(l => l.Language.Length is 0 or > 50) ? "Name each language, up to 50 characters." : null;

    private static string? ListProblem(string name, List<string> list) =>
        list.Count > MaxList || list.Any(x => x.Length > 100) ? $"The {name}: at most {MaxList}, each up to 100 characters." : null;

    private static string? T(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static List<string> List(List<string>? list) => (list ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    // ── The application ───────────────────────────────────────────

    /// <summary>Silence from the employer: when to ask again.</summary>
    public const int FollowUpDays = 7;

    public static VacancyApplication Clean(VacancyApplication a) => a with
    {
        Via = T(a.Via), Letter = T(a.Letter), Contact = T(a.Contact), InterviewPlace = T(a.InterviewPlace),
        // A time with a zone is turned into the clock time in Israel
        InterviewAt = a.InterviewAt is not { } at ? null : at.Kind == DateTimeKind.Unspecified ? at : DateTime.SpecifyKind(IsraelTime.ToLocal(at.ToUniversalTime()), DateTimeKind.Unspecified),
    };

    public static string? Check(VacancyApplication a)
    {
        if (a.Letter?.Length > MaxLong) return $"The letter can be up to {MaxLong} characters.";
        if (a.Contact?.Length > MaxText) return $"The contact can be up to {MaxText} characters.";
        if (a.Via?.Length > MaxShort) return $"Where it was sent can be up to {MaxShort} characters.";
        if (a.InterviewPlace?.Length > MaxText) return $"The place of the interview can be up to {MaxText} characters.";
        foreach (var year in new[] { a.AppliedOn?.Year, a.FollowUpOn?.Year, a.InterviewAt?.Year }) if (year is < 2000 or > 2100) return "Check the year of the dates.";
        return a.InterviewAt is { } at && IsraelTime.ToUtc(at) is null ? IsraelTime.InvalidTime : null;
    }

    // ── CVs ───────────────────────────────────────────────────────

    public const int MaxCvs = 20;
    public const int MaxCvBytes = 3 * 1024 * 1024;

    /// <summary>The type of a CV file by its name, when its first bytes agree; null for anything else.</summary>
    public static string? CvType(string fileName, ReadOnlySpan<byte> content) => Path.GetExtension(fileName).ToLowerInvariant() switch
    {
        ".pdf" when content.StartsWith("%PDF"u8) => "application/pdf",
        ".docx" when content.StartsWith("PK\x03\x04"u8) => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ".doc" when content.StartsWith((ReadOnlySpan<byte>)[0xD0, 0xCF, 0x11, 0xE0]) => "application/msword",
        _ => null,
    };

    // ── The same vacancy twice ────────────────────────────────────

    /// <summary>Marks added by whoever shared the link; they do not change the page.</summary>
    private static bool IsTracking(string name) => name.StartsWith("utm_", StringComparison.OrdinalIgnoreCase)
        || name.ToLowerInvariant() is "gclid" or "fbclid" or "ref" or "refid" or "trk" or "trackingid" or "position" or "pagenum" or "source" or "src";

    public static string? UrlKey(string? url)
    {
        if (url is null || !Uri.TryCreate(url, UriKind.Absolute, out var u)) return null;
        var host = u.Host.ToLowerInvariant();
        foreach (var prefix in new[] { "www.", "m." }) if (host.StartsWith(prefix)) host = host[prefix.Length..];
        // One vacancy opens at il.linkedin.com and www.linkedin.com
        if (host.EndsWith(".linkedin.com")) host = "linkedin.com";
        var query = string.Join('&', u.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries).Where(p => !IsTracking(p.Split('=')[0])).Order(StringComparer.Ordinal));
        var key = $"{host}{u.AbsolutePath.TrimEnd('/')}{(query.Length > 0 ? "?" + query : "")}";
        return key.Length <= 400 ? key : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
    }

    /// <summary>The vacancy already saved: the same page, or the same title at the same company.</summary>
    public static Task<Vacancy?> FindSame(AppDbContext db, string userId, VacancyFacts f, Guid? except, CancellationToken ct)
    {
        var key = UrlKey(f.Url); var title = f.Title.ToLower(); var company = f.Company?.ToLower();
        return db.Vacancies.FirstOrDefaultAsync(v => v.UserId == userId && v.Id != except
            && ((key != null && v.UrlKey == key) || (company != null && v.Company != null && v.Company.ToLower() == company && v.Title.ToLower() == title)), ct);
    }

    // ── Saving with history ───────────────────────────────────────

    public static void SetFacts(Vacancy v, VacancyFacts f)
    {
        // A value that is no longer the one read in the text loses its words
        if (v.Reading.Quotes.Count > 0)
        {
            var (before, after) = (Node(v.Facts), Node(f));
            v.Reading = v.Reading with { Quotes = v.Reading.Quotes.Where(q => after.ContainsKey(q.Key) && JsonNode.DeepEquals(before[q.Key], after[q.Key])).ToDictionary() };
        }
        v.Facts = f;
        v.Title = f.Title;
        v.Company = f.Company;
        v.UrlKey = UrlKey(f.Url);
    }

    private static JsonObject Node<T>(T value) => JsonSerializer.SerializeToNode(value, FactsJson.Options)!.AsObject();

    public static VacancyFacts Without(VacancyFacts f, IEnumerable<string> names)
    {
        var node = Node(f);
        foreach (var name in names) node.Remove(name);
        return node.Deserialize<VacancyFacts>(FactsJson.Options)!;
    }

    public static VacancyEvent Note(Vacancy v, VacancyEventKind kind, string text, string author, bool byUser)
    {
        v.UpdatedAt = DateTime.UtcNow;
        return new VacancyEvent { VacancyId = v.Id, Kind = kind, Text = text.Length > MaxComment ? text[..MaxComment] : text, AuthorName = author, ByUser = byUser, CreatedAt = v.UpdatedAt };
    }

    /// <summary>The new status with its line for the history. Once applied, the day and the reminder to ask again are set, if they are not yet.</summary>
    public static VacancyEvent SetStatus(Vacancy v, VacancyStatus status, string author, bool byUser)
    {
        var note = Note(v, VacancyEventKind.Status, $"{v.Status} → {status}", author, byUser);
        v.Status = status;
        if (status == VacancyStatus.Applied && v.Application.AppliedOn is null)
        {
            var today = DateOnly.FromDateTime(IsraelTime.ToLocal(DateTime.UtcNow));
            v.Application = v.Application with { AppliedOn = today, FollowUpOn = v.Application.FollowUpOn ?? today.AddDays(FollowUpDays) };
        }
        return note;
    }

    /// <summary>The names of the facts that differ, in words: "salary from, work days".</summary>
    public static List<string> Changed<T>(T before, T after)
    {
        var a = JsonSerializer.SerializeToNode(before, FactsJson.Options)!.AsObject();
        var b = JsonSerializer.SerializeToNode(after, FactsJson.Options)!.AsObject();
        return a.Select(x => x.Key).Union(b.Select(x => x.Key)).Where(k => a[k]?.ToJsonString() != b[k]?.ToJsonString())
            .Select(k => string.Concat(k.Select(ch => char.IsUpper(ch) ? " " + char.ToLowerInvariant(ch) : ch.ToString()))).ToList();
    }
}
