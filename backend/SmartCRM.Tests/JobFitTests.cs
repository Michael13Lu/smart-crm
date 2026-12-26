using SmartCRM.API.Services;
using SmartCRM.Core.Entities;

namespace SmartCRM.Tests;

/// <summary>How a vacancy is compared with a search profile: hours across time zones, unknown facts, levels, weights.</summary>
public class JobFitTests
{
    private const DayOfWeek Sun = DayOfWeek.Sunday, Mon = DayOfWeek.Monday, Tue = DayOfWeek.Tuesday, Wed = DayOfWeek.Wednesday, Thu = DayOfWeek.Thursday, Fri = DayOfWeek.Friday, Sat = DayOfWeek.Saturday;
    private static readonly DateTime Winter = new(2026, 12, 27, 9, 0, 0, DateTimeKind.Utc);

    /// <summary>Free on weekday evenings past midnight, on Friday from 13:00 and all Saturday.</summary>
    private static readonly JobCriteria Evenings = new()
    {
        Free = [new() { Days = [Sun, Mon, Tue, Wed, Thu], From = "17:00", To = "01:00" }, new() { Days = [Fri], From = "13:00", To = "00:00" }, new() { Days = [Sat], From = "00:00", To = "00:00" }],
    };

    private static JobCriteria With(JobCriteria c, params (JobCriterion Criterion, CriterionLevel Level, int Weight)[] rules) =>
        c with { Rules = rules.ToDictionary(r => r.Criterion, r => new CriterionRule { Level = r.Level, Weight = r.Weight }) };
    private static Fit Of(VacancyFacts v, JobCriteria c, DateTime? now = null) => JobFit.Evaluate(v, new JobProfile { Name = "P", Criteria = c }, now ?? Winter);
    private static FitCheck Check(VacancyFacts v, JobCriteria c, JobCriterion criterion, DateTime? now = null) => Of(v, c, now).Checks.Single(x => x.Criterion == criterion);
    private static VacancyFacts Shift(string from, string to, string? zone, params DayOfWeek[] days) => new() { Title = "Job", WorkFrom = from, WorkTo = to, WorkTimeZone = zone, WorkDays = [.. days] };

    [Theory]
    [InlineData("17:00", "01:00", FitAnswer.Yes)] // a night shift that ends the next day
    [InlineData("18:00", "22:00", FitAnswer.Yes)]
    [InlineData("16:30", "22:00", FitAnswer.No)]
    [InlineData("20:00", "02:00", FitAnswer.No)]
    [InlineData("09:00", "17:00", FitAnswer.No)]
    public void Evening_shifts_fit_and_longer_ones_do_not(string from, string to, FitAnswer answer) =>
        Assert.Equal(answer, Check(Shift(from, to, "Asia/Jerusalem", Mon, Wed), Evenings, JobCriterion.Schedule).Answer);

    [Fact]
    public void Free_time_that_goes_on_after_midnight_is_one_stretch()
    {
        // Friday 13:00 to midnight and the whole of Saturday; Saturday ends at midnight and Sunday starts at 17:00
        Assert.Equal(FitAnswer.Yes, Check(Shift("22:00", "06:00", "Asia/Jerusalem", Fri), Evenings, JobCriterion.Schedule).Answer);
        var saturday = Check(Shift("22:00", "06:00", "Asia/Jerusalem", Fri, Sat), Evenings, JobCriterion.Schedule);
        Assert.Equal(FitAnswer.No, saturday.Answer);
        Assert.EndsWith("not free: Sat", saturday.Detail);
    }

    [Fact]
    public void Hours_are_converted_from_the_employers_time_zone()
    {
        // 10:00–18:00 in New York is 17:00–01:00 in Israel
        var ny = Check(Shift("10:00", "18:00", "America/New_York", Mon, Tue, Wed, Thu), Evenings, JobCriterion.Schedule);
        Assert.Equal((FitAnswer.Yes, "17:00–01:00 your time"), (ny.Answer, ny.Detail));
        Assert.Equal(FitAnswer.No, Check(Shift("09:00", "17:00", "America/New_York", Mon), Evenings, JobCriterion.Schedule).Answer);
        // Monday morning in Tokyo is Sunday night in Israel
        Assert.Equal(FitAnswer.Yes, Check(Shift("02:00", "07:00", "Asia/Tokyo", Mon), Evenings, JobCriterion.Schedule).Answer);
    }

    [Fact]
    public void A_job_that_fits_only_until_the_clocks_change_is_to_clarify()
    {
        // India has no summer time: 20:30 there is 17:00 in Israel in winter and 18:00 in summer
        Assert.Equal(FitAnswer.Yes, Check(Shift("20:30", "03:30", "Asia/Kolkata", Mon), Evenings, JobCriterion.Schedule).Answer);
        var late = Check(Shift("20:30", "04:30", "Asia/Kolkata", Mon), Evenings, JobCriterion.Schedule);
        Assert.Equal(FitAnswer.Unknown, late.Answer);
        Assert.Contains("17:00–01:00 your time now, 18:00–02:00 in half a year", late.Detail);
        Assert.Equal(FitAnswer.Unknown, Check(Shift("20:30", "04:30", "Asia/Kolkata", Mon), Evenings, JobCriterion.Schedule, new DateTime(2026, 7, 5, 9, 0, 0, DateTimeKind.Utc)).Answer);
    }

    [Fact]
    public void What_is_not_stated_is_never_guessed()
    {
        Assert.Equal("working hours not stated", Check(new VacancyFacts { Title = "Job" }, Evenings, JobCriterion.Schedule).Detail);
        Assert.Equal("working days not stated", Check(Shift("17:00", "20:00", "Asia/Jerusalem"), Evenings, JobCriterion.Schedule).Detail);
        Assert.Equal("time zone not stated", Check(Shift("17:00", "20:00", null, Mon), Evenings, JobCriterion.Schedule).Detail);
        // An employer in the user's own country keeps its hours
        Assert.Equal(FitAnswer.Yes, Check(Shift("17:00", "20:00", null, Mon) with { EmployerCountry = "israel" }, Evenings, JobCriterion.Schedule).Answer);
        Assert.Equal(FitAnswer.Yes, Check(new VacancyFacts { Title = "Job", FlexibleHours = true }, Evenings, JobCriterion.Schedule).Answer);
        // Nothing asked for: nothing compared
        Assert.DoesNotContain(Of(new VacancyFacts { Title = "Job" }, new JobCriteria()).Checks, c => c.Criterion is JobCriterion.Schedule or JobCriterion.Salary or JobCriterion.Occupation);
    }

    [Fact]
    public void Required_criteria_decide_the_group_and_weights_the_score()
    {
        var c = With(Evenings with { Formats = [WorkFormat.Remote], SalaryMin = 50, Skills = ["C#", ".NET"] },
            (JobCriterion.Schedule, CriterionLevel.Required, 3), (JobCriterion.Format, CriterionLevel.Required, 2), (JobCriterion.Salary, CriterionLevel.Preferred, 1), (JobCriterion.Skills, CriterionLevel.Preferred, 4),
            (JobCriterion.FromMyCountry, CriterionLevel.Ignore, 1), (JobCriterion.Education, CriterionLevel.Ignore, 1), (JobCriterion.OfficeTraining, CriterionLevel.Ignore, 1), (JobCriterion.PaidAccess, CriterionLevel.Ignore, 1));
        var v = Shift("18:00", "22:00", "Asia/Jerusalem", Mon) with { Format = WorkFormat.Remote, Description = "We write in Java" };
        var fit = Of(v, c);
        // 5 of 10 confirmed; the pay (1) is not stated; the skills are not the user's, which only costs points
        Assert.Equal((FitGroup.Fits, 50, 90), (fit.Group, fit.Score, fit.Known));
        Assert.Equal(90, Of(v with { Requirements = "Strong C#, .NET" }, c).Score);
        Assert.Equal(FitGroup.No, Of(v with { Format = WorkFormat.Office }, c).Group);
        Assert.Equal(FitGroup.Clarify, Of(v with { Format = null }, c).Group);
        Assert.Equal(("casino", FitGroup.No), (Of(v with { Description = "Online casino support" }, c with { ExcludeWords = ["casino"] }).Excluded, Of(v with { Description = "Online casino support" }, c with { ExcludeWords = ["casino"] }).Group));
    }

    [Fact]
    public void Writing_and_speaking_a_language_are_apart()
    {
        var c = With(new JobCriteria { Languages = [new() { Language = "English", Written = LanguageLevel.Intermediate, Spoken = LanguageLevel.None }] }, (JobCriterion.Languages, CriterionLevel.Required, 1));
        VacancyFacts Asks(string language, LanguageLevel? written, LanguageLevel? spoken) => new() { Title = "Job", Languages = [new() { Language = language, Written = written, Spoken = spoken }] };
        Assert.Equal(FitGroup.Fits, Of(Asks("english", LanguageLevel.Basic, LanguageLevel.None), c).Group);
        Assert.Equal(FitGroup.No, Of(Asks("English", LanguageLevel.Basic, LanguageLevel.Basic), c).Group);
        Assert.Equal(FitGroup.Clarify, Of(Asks("English", LanguageLevel.Basic, null), c).Group);
        Assert.Equal(FitGroup.No, Of(Asks("German", LanguageLevel.Basic, LanguageLevel.None), c).Group);
        Assert.Equal(FitGroup.Clarify, Of(new VacancyFacts { Title = "Job" }, c).Group);
        Assert.Equal(FitGroup.Fits, Of(new VacancyFacts { Title = "Job", Languages = [] }, c).Group);
    }

    [Fact]
    public void Pay_is_compared_per_month_and_only_in_the_same_currency()
    {
        var c = new JobCriteria { SalaryMin = 50 };
        VacancyFacts Pays(decimal to, PayPeriod per, string currency = "ILS", decimal? hours = null) => new() { Title = "Job", SalaryTo = to, SalaryPer = per, Currency = currency, HoursPerWeek = hours };
        Assert.Equal(FitAnswer.Yes, Check(Pays(50, PayPeriod.Hour), c, JobCriterion.Salary).Answer);
        Assert.Equal(FitAnswer.Yes, Check(Pays(5000, PayPeriod.Month, hours: 20), c, JobCriterion.Salary).Answer);
        var full = Check(Pays(5000, PayPeriod.Month), c, JobCriterion.Salary);
        Assert.Equal(FitAnswer.No, full.Answer);
        Assert.Contains("counted as 40 h a week", full.Detail);
        Assert.Equal(FitAnswer.Unknown, Check(Pays(900, PayPeriod.Hour, "USD"), c, JobCriterion.Salary).Answer);
    }

    [Fact]
    public void Silence_about_payments_does_not_hide_a_vacancy_but_a_payment_does()
    {
        var c = With(new JobCriteria(), (JobCriterion.PaidAccess, CriterionLevel.Required, 1), (JobCriterion.FromMyCountry, CriterionLevel.Ignore, 1));
        Assert.Equal(FitGroup.Fits, Of(new VacancyFacts { Title = "Job" }, c).Group);
        Assert.Equal(FitGroup.No, Of(new VacancyFacts { Title = "Job", PaidAccess = true }, c).Group);
    }

    [Theory]
    [InlineData("Java developer", "java", true)]
    [InlineData("JavaScript developer", "java", false)]
    [InlineData("C# and .NET", "c#", true)]
    [InlineData("C# and .NET", ".net", true)]
    [InlineData("דרוש מתכנת לעבודה בערב", "מתכנת", true)]
    [InlineData("", "java", false)]
    public void Words_are_found_whole(string text, string word, bool found) => Assert.Equal(found, JobFit.HasWord(text, word));

    [Theory]
    [InlineData("https://www.alljobs.co.il/Search/UploadSingle.aspx?JobID=123&utm_source=x", "http://alljobs.co.il/Search/UploadSingle.aspx?JobID=123", true)]
    [InlineData("https://www.alljobs.co.il/Search/UploadSingle.aspx?JobID=123", "https://www.alljobs.co.il/Search/UploadSingle.aspx?JobID=124", false)]
    [InlineData("https://il.linkedin.com/jobs/view/99/?refId=a&trackingId=b", "https://www.linkedin.com/jobs/view/99", true)]
    [InlineData("https://remoteok.com/a#apply", "https://remoteok.com/a/", true)]
    public void Links_to_one_page_are_the_same(string a, string b, bool same) => Assert.Equal(same, VacancyRules.UrlKey(a) == VacancyRules.UrlKey(b));
}
