namespace SmartCRM.Core.Entities;

// Find job: the user's search for a paid position. Apart from Find work (JobLead), which looks for orders and freelance
// projects: its own page, its own tables, its own functions for the assistants. Nothing here reads or changes the other.

public enum VacancyStatus { New, Considering, Preparing, Applied, Waiting, Interview, Test, Offer, Accepted, Refused, Skipped }
public enum WorkFormat { Remote, Hybrid, Office }
public enum EmploymentKind { FullTime, PartTime, Project, Hourly }
public enum ContractKind { Employee, Contractor }
public enum PayPeriod { Hour, Month, Year }
public enum LanguageLevel { None, Basic, Intermediate, Fluent, Native }
/// <summary>A level the title of a vacancy names. Most titles name none.</summary>
public enum JobLevel { Junior, Senior, Manager }
/// <summary>How the worker talks to customers.</summary>
public enum ContactChannel { Phone, Video, Chat, Email }
/// <summary>What gives the user an advantage over other applicants.</summary>
public enum ChanceKind { MyLanguage, Training, NoExperience, Writing, MyHours, MyField }

/// <summary>A language with writing and speaking apart; null = not stated.</summary>
public sealed record LanguageSkill
{
    public string Language { get; init; } = "";
    public LanguageLevel? Written { get; init; }
    public LanguageLevel? Spoken { get; init; }
}

/// <summary>
/// What is known about a vacancy. Null always means "not stated": it is shown as unknown and never guessed.
/// Kept as one JSON column, so a new fact needs no migration.
/// </summary>
public sealed record VacancyFacts
{
    public string Title { get; init; } = "";
    public string? Company { get; init; }
    public string? Url { get; init; }
    /// <summary>Where it was found: AllJobs, a Telegram channel, the employer's site.</summary>
    public string? Source { get; init; }
    public string? Contacts { get; init; }
    public string? Description { get; init; }
    public string? Translation { get; init; }
    /// <summary>The profession and the industry in plain words.</summary>
    public string? Occupation { get; init; }
    public string? Industry { get; init; }
    public string? Requirements { get; init; }
    public List<string>? Skills { get; init; }

    public EmploymentKind? Employment { get; init; }
    public ContractKind? Contract { get; init; }
    public WorkFormat? Format { get; init; }
    public string? EmployerCountry { get; init; }
    public string? City { get; init; }
    /// <summary>Whether the employer takes people who work from the user's country.</summary>
    public bool? FromMyCountry { get; init; }

    public string? Schedule { get; init; }
    public bool? FlexibleHours { get; init; }
    public List<DayOfWeek>? WorkDays { get; init; }
    /// <summary>"HH:mm" in <see cref="WorkTimeZone"/>; an end at or before the start is on the next day.</summary>
    public string? WorkFrom { get; init; }
    public string? WorkTo { get; init; }
    public string? WorkTimeZone { get; init; }
    public decimal? HoursPerWeek { get; init; }

    public decimal? SalaryFrom { get; init; }
    public decimal? SalaryTo { get; init; }
    public string? Currency { get; init; }
    public PayPeriod? SalaryPer { get; init; }

    /// <summary>Null = not stated; empty = the text asks for none.</summary>
    public List<LanguageSkill>? Languages { get; init; }
    public decimal? ExperienceYears { get; init; }
    /// <summary>The field these years must be in: sales, web development.</summary>
    public string? ExperienceIn { get; init; }
    /// <summary>The experience is an advantage, not a must.</summary>
    public bool? ExperienceOptional { get; init; }
    /// <summary>New workers are taught the job.</summary>
    public bool? Training { get; init; }
    public List<ContactChannel>? Channels { get; init; }
    public bool? DegreeRequired { get; init; }
    public bool? OfficeTraining { get; init; }
    /// <summary>The applicant has to pay: a subscription, a fee, a course.</summary>
    public bool? PaidAccess { get; init; }
    /// <summary>Signs of a fraud or anything else to be careful about.</summary>
    public string? Warnings { get; init; }
    public string? Questions { get; init; }

    public DateOnly? PostedOn { get; init; }
    public DateOnly? CheckedOn { get; init; }
    public DateOnly? Deadline { get; init; }
    /// <summary>The vacancy is no longer open.</summary>
    public bool Closed { get; init; }

    public string? NextStep { get; init; }
    public DateOnly? NextStepOn { get; init; }
}

/// <summary>The user's application for a vacancy: what he sent, to whom, and when to do the next thing. He sends it himself.</summary>
public sealed record VacancyApplication
{
    public DateOnly? AppliedOn { get; init; }
    /// <summary>Where it was sent: AllJobs, by email, the employer's site.</summary>
    public string? Via { get; init; }
    public Guid? CvId { get; init; }
    /// <summary>The name of the CV when it was chosen; it stays when the CV is deleted.</summary>
    public string? CvName { get; init; }
    public string? Letter { get; init; }
    /// <summary>The assistant that wrote the letter; null once the user changed it or wrote it himself.</summary>
    public string? LetterBy { get; init; }
    public string? Contact { get; init; }
    /// <summary>The clock time in Israel, without a zone.</summary>
    public DateTime? InterviewAt { get; init; }
    public string? InterviewPlace { get; init; }
    /// <summary>When to ask the employer again if there is no answer.</summary>
    public DateOnly? FollowUpOn { get; init; }
}

/// <summary>What a language model read in the text of the vacancy.</summary>
public sealed record VacancyReading
{
    public DateTime? At { get; init; }
    /// <summary>The model.</summary>
    public string? By { get; init; }
    /// <summary>The facts it found, by their names, with the words of the vacancy; empty words for what it wrote itself, such as the translation.</summary>
    public Dictionary<string, string> Quotes { get; init; } = [];
    /// <summary>Names of facts thrown away because their words are not in the text.</summary>
    public List<string> LeftOut { get; init; } = [];
    public int Tries { get; init; }
    public string? Problem { get; init; }
}

/// <summary>One side of a vacancy with the words it rests on.</summary>
public sealed record AnalysisPoint
{
    public string Text { get; init; } = "";
    public string Quote { get; init; } = "";
}

/// <summary>The strong and weak sides of a vacancy, in a language model's opinion.</summary>
public sealed record VacancyAnalysis
{
    /// <summary>Null = not analyzed yet.</summary>
    public DateTime? At { get; init; }
    public string? By { get; init; }
    /// <summary>The profile it was compared with.</summary>
    public string? Profile { get; init; }
    public string? Summary { get; init; }
    public string? Advice { get; init; }
    public List<AnalysisPoint> Strengths { get; init; } = [];
    public List<AnalysisPoint> Weaknesses { get; init; } = [];
    public List<string> Missing { get; init; } = [];
    public List<string> MyStrengths { get; init; } = [];
    public List<string> MyGaps { get; init; } = [];
    /// <summary>What the vacancy asks and the profile says nothing about: he may have it.</summary>
    public List<string> NotInProfile { get; init; } = [];
    /// <summary>Signs of a fraud or of a bad deal, by name.</summary>
    public List<string> Risks { get; init; } = [];
    /// <summary>Points thrown away because their words are not in the text.</summary>
    public int LeftOut { get; init; }
}

/// <summary>One version of the user's CV. The file never changes: a new version is a new CV.</summary>
public class JobCv
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser? User { get; set; }
    public string Name { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public int Size { get; set; }
    /// <summary>Never loaded for a list.</summary>
    public byte[] Content { get; set; } = [];
    /// <summary>The words of the CV when the user pasted them; a .docx is read by itself.</summary>
    public string? Text { get; set; }
    /// <summary>The user lets his assistants read the text, to write letters from it.</summary>
    public bool ForAssistants { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Vacancy
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser? User { get; set; }

    public VacancyFacts Facts { get; set; } = new();
    /// <summary>Copies from the facts that the database searches by.</summary>
    public string Title { get; set; } = string.Empty;
    public string? Company { get; set; }
    /// <summary>The address without what differs between links to the same page; unique per user.</summary>
    public string? UrlKey { get; set; }

    public VacancyStatus Status { get; set; } = VacancyStatus.New;
    public VacancyApplication Application { get; set; } = new();
    public VacancyReading Reading { get; set; } = new();
    public VacancyAnalysis Analysis { get; set; } = new();
    /// <summary>Waits to be read by a language model.</summary>
    public bool ReadWanted { get; set; }
    public string AddedBy { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public List<VacancyEvent> Events { get; set; } = [];
}

public enum VacancyEventKind { Added, Status, Changed, Comment }

/// <summary>One line of a vacancy's history: a comment, a new status, or which facts changed.</summary>
public class VacancyEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid VacancyId { get; set; }
    public Vacancy? Vacancy { get; set; }
    public VacancyEventKind Kind { get; set; }
    public string Text { get; set; } = string.Empty;
    public string AuthorName { get; set; } = string.Empty;
    public bool ByUser { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>What the user looks for. He can have several: IT, any evening job, weekends.</summary>
public class JobProfile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser? User { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public JobCriteria Criteria { get; set; } = new();
    public JobSearchSettings Search { get; set; } = new();
    /// <summary>When vacancies were last searched for with this profile, by the schedule or by hand.</summary>
    public DateTime? LastSearchAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>How the system itself searches for vacancies with a profile.</summary>
public sealed record JobSearchSettings
{
    /// <summary>Search by the schedule; by hand it can always be started.</summary>
    public bool Auto { get; init; }
    /// <summary>"HH:mm" in the profile's time zone.</summary>
    public List<string> Times { get; init; } = ["08:00"];
    /// <summary>Empty = every day.</summary>
    public List<DayOfWeek> Days { get; init; } = [];
    /// <summary>A Telegram message about new vacancies.</summary>
    public bool Notify { get; init; } = true;
    /// <summary>Save everything the sources give, also what does not fit: the user filters the list himself. Otherwise only the best, by the profile.</summary>
    public bool SaveAll { get; init; } = true;
    /// <summary>Also save vacancies that do not state something required.</summary>
    public bool IncludeClarify { get; init; } = true;
    /// <summary>A language model reads the text of new vacancies: a translation and the facts the board did not mark.</summary>
    public bool Read { get; init; } = true;
    /// <summary>At most this many new vacancies in one search, the best first; with <see cref="SaveAll"/>, how many of the new ones a model reads and Telegram tells about.</summary>
    public int MaxNew { get; init; } = 10;
    /// <summary>Names of the sources; empty = all.</summary>
    public List<string> Sources { get; init; } = [];
    /// <summary>What to ask the web search; empty = words made of the profile.</summary>
    public List<string> WebQueries { get; init; } = [];
}

/// <summary>What one source gave in one search.</summary>
public sealed record SourceReport
{
    public string Source { get; init; } = "";
    public int Found { get; init; }
    public string? Note { get; init; }
    public string? Error { get; init; }
    /// <summary>Emails only: everything that had arrived by then is read, and the next search starts from here.</summary>
    public DateTime? ReadTo { get; init; }
}

/// <summary>The numbers of one search. LeftOut: fitting ones above the limit, they come next time.</summary>
public sealed record JobSearchReport
{
    public List<SourceReport> Sources { get; init; } = [];
    public int Checked { get; init; }
    public int NotFitting { get; init; }
    public int AlreadySaved { get; init; }
    public int Added { get; init; }
    public int LeftOut { get; init; }
    /// <summary>Published so long ago that they would be deleted at once: not saved.</summary>
    public int Old { get; init; }
    /// <summary>Read by a language model before the report, and how many of them turned out not to fit.</summary>
    public int Read { get; init; }
    public int ReadNotFitting { get; init; }
    public bool Notified { get; init; }
}

/// <summary>One search for vacancies: the history the user sees.</summary>
public class JobSearchRun
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser? User { get; set; }
    /// <summary>The profile may be deleted later: its name stays.</summary>
    public Guid ProfileId { get; set; }
    public string ProfileName { get; set; } = string.Empty;
    public bool Manual { get; set; }
    public JobSearchReport Report { get; set; } = new();
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
}

public enum CriterionLevel { Ignore, Preferred, Required }

public enum JobCriterion
{
    Occupation, Industry, Skills, Employment, Contract, Format, EmployerCountry, FromMyCountry, City,
    Schedule, HoursPerWeek, Salary, Languages, Experience, Education, OfficeTraining, PaidAccess, Age, Level,
}

/// <summary>How much one criterion matters. Weight 1–5 counts in the score.</summary>
public sealed record CriterionRule
{
    public CriterionLevel Level { get; init; } = CriterionLevel.Preferred;
    public int Weight { get; init; } = 1;
}

/// <summary>When the user is free: "HH:mm" in his time zone; an end at or before the start is on the next day.</summary>
public sealed record FreeTime
{
    public List<DayOfWeek> Days { get; init; } = [];
    public string From { get; init; } = "";
    public string To { get; init; } = "";
}

/// <summary>The user's experience in one field, which may have several names, separated by commas: "sales, selling, מכירות".</summary>
public sealed record FieldExperience
{
    public string Field { get; init; } = "";
    public decimal Years { get; init; }
}

/// <summary>Every part may be empty: a profile with only free hours finds a job of any profession.</summary>
public sealed record JobCriteria
{
    public string TimeZone { get; init; } = "Asia/Jerusalem";
    public string Country { get; init; } = "Israel";
    public List<FreeTime> Free { get; init; } = [];
    public List<string> Occupations { get; init; } = [];
    public List<string> Industries { get; init; } = [];
    public List<string> Skills { get; init; } = [];
    /// <summary>A vacancy with one of these words does not fit.</summary>
    public List<string> ExcludeWords { get; init; } = [];
    public List<EmploymentKind> Employment { get; init; } = [];
    public List<ContractKind> Contracts { get; init; } = [];
    public List<WorkFormat> Formats { get; init; } = [];
    public List<string> EmployerCountries { get; init; } = [];
    public List<string> Cities { get; init; } = [];
    public decimal? HoursMin { get; init; }
    public decimal? HoursMax { get; init; }
    public decimal? SalaryMin { get; init; }
    public string SalaryCurrency { get; init; } = "ILS";
    public PayPeriod SalaryPer { get; init; } = PayPeriod.Hour;
    /// <summary>What the user knows. A language not listed is one he does not know.</summary>
    public List<LanguageSkill> Languages { get; init; } = [];
    public decimal? ExperienceYears { get; init; }
    /// <summary>The same by fields. When filled in, years asked in any other field are years he does not have.</summary>
    public List<FieldExperience> Experience { get; init; } = [];
    /// <summary>Levels he applies for, by the title; empty = any. A title that names no level always passes.</summary>
    public List<JobLevel> Levels { get; init; } = [];
    /// <summary>Which advantages bring a vacancy into the short list; empty = none is needed.</summary>
    public List<ChanceKind> Chances { get; init; } = [.. Enum.GetValues<ChanceKind>()];
    /// <summary>For who does not look for office work: one that names a city and says nothing about working from home stays out of the short list.</summary>
    public bool SkipLikelyOnSite { get; init; } = true;
    public bool HasDegree { get; init; }
    public int? MaxAgeDays { get; init; }
    public string? Notes { get; init; }
    /// <summary>A criterion without a rule is preferred, weight 1.</summary>
    public Dictionary<JobCriterion, CriterionRule> Rules { get; init; } = [];
}
