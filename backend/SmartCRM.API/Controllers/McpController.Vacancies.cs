using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Controllers;

/// <summary>The MCP tools of Find job: assistants search the internet themselves and bring vacancies; the system compares them with the user's profiles.</summary>
public partial class McpController
{
    private const int MaxVacancyBatch = 20;
    private static readonly JsonSerializerOptions StrictFacts = new(FactsJson.Options) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    private static IEnumerable<JsonObject> VacancyTools() =>
    [
        Tool("list_job_profiles", "List job search profiles",
            "What paid position the user looks for, one profile per kind of job: free hours in his time zone, format, languages, pay. " +
            "rules say how much each criterion matters: Required, Preferred or Ignore; one without a rule is Preferred. Read this before you search for vacancies. " +
            "This is Find job; orders and freelance projects are Find work (search_find_work).",
            readOnly: true),
        Tool("save_job_profile", "Save a job search profile",
            "Adds a search profile, or changes one (give its id; only the fields you give change, a list is replaced whole). Only with what the user told you. Needs a key that may work with vacancies.",
            readOnly: false,
            ("id", Text("The profile's id from list_job_profiles; leave out for a new one."), false),
            ("name", Text("Its name, e.g. \"Evening, remote\". Needed for a new one."), false),
            ("enabled", Bool("Whether vacancies are compared with it (default true)."), false),
            ("criteria", ObjectSchema(CriteriaFields()), false),
            ("search", ObjectSchema(
            [
                ("auto", Bool("Smart CRM itself searches job boards by a schedule."), false),
                ("times", Texts($"When, HH:mm in the profile's time zone, up to {VacancyRules.MaxTimes} times a day (default 08:00)."), false),
                ("days", Choices<DayOfWeek>("On which days; empty = every day."), false),
                ("notify", Bool("A Telegram message about new vacancies."), false),
                ("includeClarify", Bool("Also save those that do not state something required."), false),
                ("read", Bool("A language model reads new vacancies: a translation and the facts the board did not mark (default true)."), false),
                ("maxNew", Number("New vacancies in one search, 1–50."), false),
                ("sources", new JsonObject { ["type"] = "array", ["description"] = "Which sources; empty = all.", ["items"] = Choice("", [.. VacancySources.All.Select(s => s.Name), VacancySources.Mail, VacancySources.Web]) }, false),
                ("webQueries", Texts($"What to ask the web search, up to {WebVacancies.MaxQueries}, best in Hebrew, e.g. דרושים תמיכה טכנית משמרת ערב; empty = made of the profile."), false),
            ]), false)),
        Tool("run_job_search", "Search job boards now",
            "Smart CRM searches with one profile right away: remote job boards that allow it, the user's job alert emails and, when it is switched on, a web search of Israeli job sites. New fitting vacancies are saved; the answer is the report of the search. " +
            "These boards list mostly remote jobs in English: search other sites yourself and use add_vacancies. Needs a key that may work with vacancies.",
            readOnly: false,
            ("profileId", Text("The profile's id from list_job_profiles."), true)),
        Tool("list_job_searches", "List job searches",
            "The latest searches: what each source gave, how many vacancies were compared, added or left out, and which source failed.",
            readOnly: true,
            ("limit", Number($"How many, 1–{MaxListed} (default 20)."), false)),
        Tool("list_vacancies", "List vacancies",
            "The user's saved vacancies with how they fit his profiles: Fits, Clarify (something required is not stated) or No; score 0–100 is what is confirmed to match. " +
            "recommended marks the short list, where he has a real chance; chances says why. Those first. Skipped, refused and closed ones only when asked for.",
            readOnly: true,
            ("query", Text("Words in the title or the company."), false),
            ("status", Choice("Only this status.", Enum.GetNames<VacancyStatus>()), false),
            ("fit", Choice("Only this group.", Enum.GetNames<FitGroup>()), false),
            ("recommended", Bool("Only the short list: nothing speaks clearly against him, and something (chances) speaks for him."), false),
            ("profileId", Text("Compare with this profile only (default: the one each suits best)."), false),
            ("includeClosed", Bool("Include skipped, refused and closed ones (default false)."), false),
            ("limit", Number($"How many, 1–{MaxListed} (default 20)."), false)),
        Tool("get_vacancy", "Get a vacancy",
            "Everything about one vacancy: the facts, each criterion with its answer for every profile, the user's application (which CV and letter he sent, when to follow up), the history and comments.",
            readOnly: true,
            ("id", Text("The vacancy's id from list_vacancies."), true)),
        Tool("add_vacancies", "Add vacancies",
            $"Saves 1–{MaxVacancyBatch} vacancies you found for the user. Give only facts the vacancy itself states and leave out the rest: unknown is shown as unknown, never guess. " +
            "One already saved is not added again. Check that the link opens the vacancy and that it is still open. Needs a key that may work with vacancies.",
            readOnly: false,
            ("vacancies", new JsonObject
            {
                ["type"] = "array", ["minItems"] = 1, ["maxItems"] = MaxVacancyBatch, ["description"] = "The vacancies.",
                ["items"] = ObjectSchema([.. FactFields().Select(f => (f.Name, f.Schema, f.Name is "title" or "url" or "source"))]),
            }, true)),
        Tool("update_vacancy", "Update a vacancy",
            "Changes a vacancy: only the facts you give change, null empties one. A status only when the user said so. " +
            "Applications are sent by the user himself, never from here. Needs a key that may work with vacancies.",
            readOnly: false,
            [
                ("id", Text("The vacancy's id from list_vacancies."), true),
                ("status", Choice("Its new status.", Enum.GetNames<VacancyStatus>()), false),
                ("comment", Text($"A line for its history, up to {VacancyRules.MaxComment} characters."), false),
                .. FactFields(),
            ]),
        Tool("list_cvs", "List the user's CVs",
            "The versions of the user's CV with their text, for those he opened to assistants. Phones and emails are hidden. Write a cover letter only from these facts.",
            readOnly: true),
        Tool("save_application", "Save a job application",
            "Leaves a draft of the cover letter in a vacancy, or writes down what the user told you: which CV he sent, where, the contact, the interview, when to ask again. Only the fields you give change, null empties one. " +
            "Nothing is sent: he sends it himself. A letter he already sent cannot be changed. Needs a key that may work with vacancies.",
            readOnly: false,
            ("id", Text("The vacancy's id from list_vacancies."), true),
            ("letter", Text($"The cover letter in the language of the vacancy, up to {MaxDraftLetter} characters. Only facts from his CV; short and concrete, no placeholders except his phone and email."), false),
            ("replaceLetter", Bool("true = replace the letter that is already there; only when he asked. The old one stays in the history."), false),
            ("cvId", Text("The CV that fits this vacancy, or the one he sent: its id from list_cvs."), false),
            ("applied", Bool("true only when the user said he has sent the application."), false),
            ("appliedOn", Text("The day he sent it, YYYY-MM-DD (default today)."), false),
            ("via", Text("Where he sent it: AllJobs, by email."), false),
            ("contact", Text("Who answers there: name, phone, email."), false),
            ("interviewAt", Text("The interview as YYYY-MM-DDTHH:mm, the clock time in Israel."), false),
            ("interviewPlace", Text("Its address or link."), false),
            ("followUpOn", Text("When to remind him to ask the employer again, YYYY-MM-DD."), false)),
    ];
    private const int MaxDraftLetter = 4000;

    private static JsonObject Texts(string description) => new() { ["type"] = "array", ["maxItems"] = VacancyRules.MaxList, ["items"] = new JsonObject { ["type"] = "string" }, ["description"] = description };
    private static JsonObject Choices<T>(string description) where T : struct, Enum => new() { ["type"] = "array", ["items"] = Choice("", Enum.GetNames<T>()), ["description"] = description };
    private static JsonObject LanguageList(string description) => new()
    {
        ["type"] = "array", ["description"] = description,
        ["items"] = ObjectSchema([("language", Text("English"), true), ("written", Choice("Reading and writing.", Enum.GetNames<LanguageLevel>()), false), ("spoken", Choice("Speaking.", Enum.GetNames<LanguageLevel>()), false)]),
    };

    private static (string Name, JsonObject Schema, bool Required)[] FactFields() =>
    [
        ("title", Text("The position, as written in the vacancy."), false),
        ("url", Text("The direct link to the vacancy."), false),
        ("source", Text("Where you found it, e.g. AllJobs."), false),
        ("company", Text("The employer."), false),
        ("contacts", Text("Who to write to, as published in the vacancy."), false),
        ("description", Text($"The text of the vacancy in its own language, up to {VacancyRules.MaxLong} characters."), false),
        ("translation", Text("The same in short in Russian."), false),
        ("occupation", Text("The profession in plain words, in English."), false),
        ("industry", Text("The employer's industry, in English."), false),
        ("requirements", Text("What is asked of the applicant, in short, in Russian."), false),
        ("skills", Texts("Technologies and skills named."), false),
        ("employment", Choice("The kind of employment.", Enum.GetNames<EmploymentKind>()), false),
        ("contract", Choice("Hired as an employee or a contractor.", Enum.GetNames<ContractKind>()), false),
        ("format", Choice("Where the work is done.", Enum.GetNames<WorkFormat>()), false),
        ("employerCountry", Text("The employer's country, in English."), false),
        ("city", Text("The city, for work on the spot."), false),
        ("fromMyCountry", Bool("true = the vacancy says people living in the user's country (or anywhere) are taken; false = it says they are not."), false),
        ("schedule", Text("The hours in the vacancy's own words."), false),
        ("flexibleHours", Bool("The worker chooses the hours."), false),
        ("workDays", Choices<DayOfWeek>("The working days."), false),
        ("workFrom", Text("Start as HH:mm in workTimeZone."), false),
        ("workTo", Text("End as HH:mm; at or before the start means the next day."), false),
        ("workTimeZone", Text("The time zone of these hours, e.g. America/New_York."), false),
        ("hoursPerWeek", Money("Hours a week."), false),
        ("salaryFrom", Money("The pay, from."), false),
        ("salaryTo", Money("The pay, to."), false),
        ("currency", Text("Three letters: ILS, USD, EUR."), false),
        ("salaryPer", Choice("The period of the pay.", Enum.GetNames<PayPeriod>()), false),
        ("languages", LanguageList("Languages asked for; leave a level out when it is not stated. An empty list = it says none is needed."), false),
        ("experienceYears", Money("Years of experience required; 0 = none needed."), false),
        ("experienceIn", Text("The field these years are asked in, in English, e.g. sales."), false),
        ("experienceOptional", Bool("true = the experience is only an advantage; false = it is a must."), false),
        ("training", Bool("New workers are taught the job."), false),
        ("channels", Choices<ContactChannel>("How the worker talks to customers, only those the vacancy names."), false),
        ("degreeRequired", Bool("A degree is required."), false),
        ("officeTraining", Bool("Training has to be done in the office."), false),
        ("paidAccess", Bool("The applicant has to pay: a subscription, a fee, a course."), false),
        ("warnings", Text("Signs of a fraud or anything to be careful about, in Russian."), false),
        ("questions", Text("What to ask the employer, in Russian."), false),
        ("postedOn", Text("When it was published, YYYY-MM-DD."), false),
        ("checkedOn", Text("When you last saw it open, YYYY-MM-DD (default today for a new one)."), false),
        ("deadline", Text("The last day to apply, YYYY-MM-DD."), false),
        ("closed", Bool("true = the vacancy is no longer open."), false),
        ("nextStep", Text("What the user has to do next."), false),
        ("nextStepOn", Text("When, YYYY-MM-DD."), false),
    ];

    private static (string Name, JsonObject Schema, bool Required)[] CriteriaFields() =>
    [
        ("timeZone", Text("The user's time zone, e.g. Asia/Jerusalem."), false),
        ("country", Text("The country he works from, in English."), false),
        ("free", new JsonObject
        {
            ["type"] = "array", ["description"] = "When he is free. Several lines are allowed, also for one day.",
            ["items"] = ObjectSchema([("days", Choices<DayOfWeek>("The days on which it starts."), true), ("from", Text("HH:mm"), true), ("to", Text("HH:mm; at or before from = the next day, 00:00–00:00 = the whole day."), true)]),
        }, false),
        ("occupations", Texts("Professions, in every language vacancies are written in. Empty = any profession."), false),
        ("industries", Texts("Industries."), false),
        ("skills", Texts("Technologies and skills."), false),
        ("excludeWords", Texts("A vacancy with one of these words does not fit."), false),
        ("employment", Choices<EmploymentKind>("Kinds of employment."), false),
        ("contracts", Choices<ContractKind>("Employee, contractor."), false),
        ("formats", Choices<WorkFormat>("Remote, hybrid, office."), false),
        ("employerCountries", Texts("Only employers from these countries, in English."), false),
        ("cities", Texts("Cities for work on the spot."), false),
        ("hoursMin", Money("Hours a week, from."), false),
        ("hoursMax", Money("Hours a week, to."), false),
        ("salaryMin", Money("The lowest pay."), false),
        ("salaryCurrency", Text("Three letters, ILS by default."), false),
        ("salaryPer", Choice("The period of the pay.", Enum.GetNames<PayPeriod>()), false),
        ("languages", LanguageList("Languages he knows; one not listed counts as unknown to him."), false),
        ("experienceYears", Money("His years of experience."), false),
        ("experience", new JsonObject
        {
            ["type"] = "array", ["maxItems"] = VacancyRules.MaxList, ["description"] = "The same by fields; years asked in a field that is not here are years he does not have.",
            ["items"] = ObjectSchema([("field", Text("Its names separated by commas, in English too: software development, programming, developer."), true), ("years", Money("Years."), true)]),
        }, false),
        ("levels", Choices<JobLevel>("Levels he applies for, by the title; empty = any. A title that names no level always passes."), false),
        ("chances", Choices<ChanceKind>("What brings a vacancy into the short list: his native language is asked, training is given, no experience is needed, only writing, a shift in his free hours, experience in his field. Empty = none is needed."), false),
        ("skipLikelyOnSite", Bool("When he does not look for office work: a vacancy that names a city and says nothing about working from home stays out of the short list (default true)."), false),
        ("hasDegree", Bool("He has a degree."), false),
        ("maxAgeDays", Number("Only vacancies published within this many days."), false),
        ("notes", Text("Anything else he wants, in his words."), false),
        ("rules", new JsonObject
        {
            ["type"] = "object", ["description"] = $"How much a criterion matters, by its name: {string.Join(", ", Enum.GetNames<JobCriterion>())}.",
            ["additionalProperties"] = ObjectSchema([("level", Choice("", Enum.GetNames<CriterionLevel>()), true), ("weight", Number("1–5, 1 by default."), false)]),
        }, false),
    ];

    /// <summary>The record with the given fields laid over it; a wrong name or value is explained to the assistant.</summary>
    private static T Overlay<T>(T current, JsonObject changes) where T : class
    {
        var merged = JsonSerializer.SerializeToNode(current, FactsJson.Options)!.AsObject();
        foreach (var (name, value) in changes)
            if (value is null) merged.Remove(name); else merged[name] = value.DeepClone();
        try { return merged.Deserialize<T>(StrictFacts)!; }
        catch (Exception e) when (e is JsonException or NotSupportedException or InvalidOperationException)
        {
            var path = (e as JsonException)?.Path?.TrimStart('$', '.');
            throw new ToolProblem(string.IsNullOrEmpty(path) ? "A field has a wrong name: use only the names in the tool's description." : $"“{path}” has a wrong name or value: see the tool's description.");
        }
    }

    private Task<List<JobProfile>> ProfilesOf(Caller c, CancellationToken ct) =>
        db.JobProfiles.AsNoTracking().Where(p => p.UserId == c.UserId).OrderBy(p => p.CreatedAt).ToListAsync(ct);

    private async Task<object> ListJobProfiles(Caller c, CancellationToken ct)
    {
        var profiles = await ProfilesOf(c, ct);
        return new
        {
            count = profiles.Count,
            note = profiles.Count == 0 ? "No profile yet: ask the user what job he looks for and when he is free, then save_job_profile." : null,
            profiles = profiles.Select(ProfileView),
        };
    }

    private static object ProfileView(JobProfile p) => new { id = p.Id, name = p.Name, enabled = p.Enabled, criteria = JsonSerializer.SerializeToNode(p.Criteria, FactsJson.Options),
        search = JsonSerializer.SerializeToNode(p.Search, FactsJson.Options), lastSearchAt = p.LastSearchAt, nextSearchAt = VacancySearch.NextAt(p, DateTime.UtcNow) };

    private static object RunView(JobSearchRun r) => new { profile = r.ProfileName, at = r.StartedAt, byHand = r.Manual, report = JsonSerializer.SerializeToNode(r.Report, FactsJson.Options) };

    private async Task<object> RunJobSearch(Caller c, JsonObject a, CancellationToken ct)
    {
        Require(c.Jobs, "work with vacancies");
        var id = GuidArg(a, "profileId") ?? throw new ToolProblem("Give the profile's id from list_job_profiles.");
        var name = await db.JobProfiles.Where(p => p.Id == id && p.UserId == c.UserId).Select(p => p.Name).FirstOrDefaultAsync(ct) ?? throw new ToolProblem("No profile with that id: see list_job_profiles.");
        await CheckDailyLimit(c, 1, ct);
        Audit(c, "run_job_search", "job profile", id, name, "searched");
        return RunView(await HttpContext.RequestServices.GetRequiredService<VacancySearch>().RunAsync(id, manual: true, DateTime.UtcNow, ct));
    }

    private async Task<object> ListJobSearches(Caller c, JsonObject a, CancellationToken ct) => new
    {
        searches = (await db.JobSearchRuns.AsNoTracking().Where(r => r.UserId == c.UserId).OrderByDescending(r => r.StartedAt).Take(Limit(a)).ToListAsync(ct)).Select(RunView),
    };

    private async Task<object> SaveJobProfile(Caller c, JsonObject a, CancellationToken ct)
    {
        Require(c.Jobs, "work with vacancies");
        JobProfile p;
        if (GuidArg(a, "id") is { } id)
            p = await db.JobProfiles.FirstOrDefaultAsync(x => x.Id == id && x.UserId == c.UserId, ct) ?? throw new ToolProblem("No profile with that id: see list_job_profiles.");
        else
        {
            var given = Str(a, "name") ?? throw new ToolProblem("Give the name of a new profile, or the id of one to change.");
            var mine = await ProfilesOf(c, ct);
            if (mine.FirstOrDefault(x => string.Equals(x.Name, given, StringComparison.OrdinalIgnoreCase)) is { } same)
                return new { saved = false, note = "A profile with this name is already there. To change it, give its id.", profile = ProfileView(same) };
            if (mine.Count >= VacancyRules.MaxProfiles) throw new ToolProblem($"At most {VacancyRules.MaxProfiles} profiles.");
            db.JobProfiles.Add(p = new JobProfile { UserId = c.UserId });
        }
        if (a.ContainsKey("name")) p.Name = Str(a, "name") ?? "";
        if (BoolArg(a, "enabled") is { } enabled) p.Enabled = enabled;
        if (a["criteria"] is { } criteria)
            p.Criteria = VacancyRules.Clean(Overlay(p.Criteria, criteria as JsonObject ?? throw new ToolProblem("criteria must be an object.")));
        if (a["search"] is { } settings)
            p.Search = VacancyRules.Clean(Overlay(p.Search, settings as JsonObject ?? throw new ToolProblem("search must be an object.")));
        if ((VacancyRules.Check(p.Name, p.Criteria) ?? VacancyRules.Check(p.Search)) is { } error) throw new ToolProblem(error);
        p.UpdatedAt = DateTime.UtcNow;
        await CheckDailyLimit(c, 1, ct);
        Audit(c, "save_job_profile", "job profile", p.Id, p.Name, db.Entry(p).State == EntityState.Added ? "added" : "updated");
        await db.SaveChangesAsync(ct);
        return new { saved = true, profile = ProfileView(p) };
    }

    private async Task<object> ListVacancies(Caller c, JsonObject a, CancellationToken ct)
    {
        var profiles = await ProfilesOf(c, ct);
        if (GuidArg(a, "profileId") is { } pid)
        {
            profiles = profiles.Where(p => p.Id == pid).ToList();
            if (profiles.Count == 0) throw new ToolProblem("No profile with that id: see list_job_profiles.");
        }
        else profiles = profiles.Where(p => p.Enabled).ToList();
        var status = EnumArg<VacancyStatus>(a, "status");
        var fit = EnumArg<FitGroup>(a, "fit");
        var query = db.Vacancies.AsNoTracking().Where(v => v.UserId == c.UserId);
        if (status is not null) query = query.Where(v => v.Status == status);
        else if (BoolArg(a, "includeClosed") != true) query = query.Where(v => v.Status != VacancyStatus.Skipped && v.Status != VacancyStatus.Refused);
        if (Str(a, "query")?.ToLower() is { } words) query = query.Where(v => v.Title.ToLower().Contains(words) || (v.Company != null && v.Company.ToLower().Contains(words)));
        var all = await query.OrderByDescending(v => v.CreatedAt).Take(1000).ToListAsync(ct);
        if (status is null && BoolArg(a, "includeClosed") != true) all = all.Where(v => !v.Facts.Closed).ToList();
        var recommended = BoolArg(a, "recommended") == true;
        var list = VacanciesController.Sorted(all, profiles).Where(v => (fit is null || v.Fit?.Group == fit) && (!recommended || v.Fit?.Recommended == true)).ToList();
        return new
        {
            total = list.Count, count = Math.Min(list.Count, Limit(a)),
            vacancies = list.Take(Limit(a)).Select(v => new
            {
                id = v.Id, title = v.Facts.Title, company = v.Facts.Company, url = v.Facts.Url, source = v.Facts.Source, status = v.Status.ToString(),
                closed = v.Facts.Closed ? true : (bool?)null, postedOn = v.Facts.PostedOn, addedAt = v.CreatedAt, nextStep = v.Facts.NextStep, nextStepOn = v.Facts.NextStepOn,
                fit = v.Fit is { } f ? new { profile = f.ProfileName, group = f.Group.ToString(), score = f.Score, recommended = f.Recommended, chances = f.Chances.Select(x => x.ToString()), toClarify = Named(f, FitAnswer.Unknown), against = Named(f, FitAnswer.No), f.Excluded } : null,
            }),
        };

        static List<string>? Named(Fit f, FitAnswer answer) =>
            f.Checks.Where(x => x.Answer == answer).Select(x => $"{x.Criterion}{(x.Level == CriterionLevel.Required ? " (required)" : "")}: {x.Detail}").ToList() is { Count: > 0 } l ? l : null;
    }

    private async Task<object> GetVacancy(Caller c, JsonObject a, CancellationToken ct)
    {
        var v = await FindVacancy(c, a, ct);
        var profiles = (await ProfilesOf(c, ct)).Where(p => p.Enabled).ToList();
        var history = await db.VacancyEvents.AsNoTracking().Where(e => e.VacancyId == v.Id).OrderByDescending(e => e.CreatedAt).Take(50)
            .Select(e => new { at = e.CreatedAt, by = e.AuthorName, byUser = e.ByUser, kind = e.Kind.ToString(), text = e.Text }).ToListAsync(ct);
        return new
        {
            id = v.Id, status = v.Status.ToString(), addedBy = v.AddedBy, addedAt = v.CreatedAt,
            facts = JsonSerializer.SerializeToNode(v.Facts, FactsJson.Options),
            readByAi = v.Reading.Quotes.Count > 0 ? new { model = v.Reading.By, words = v.Reading.Quotes } : null,
            analysisByAi = v.Analysis.At is null ? null : v.Analysis,
            application = JsonSerializer.SerializeToNode(v.Application, FactsJson.Options),
            fits = JsonSerializer.SerializeToNode(profiles.Select(p => JobFit.Evaluate(v.Facts, p, DateTime.UtcNow)), FactsJson.Options), history,
        };
    }

    private async Task<object> AddVacancies(Caller c, JsonObject a, CancellationToken ct)
    {
        Require(c.Jobs, "work with vacancies");
        if (a["vacancies"] is not JsonArray { Count: > 0 } list) throw new ToolProblem($"Give vacancies: a list of 1–{MaxVacancyBatch}.");
        if (list.Count > MaxVacancyBatch) throw new ToolProblem($"At most {MaxVacancyBatch} vacancies in one call: send the rest in another.");
        await CheckDailyLimit(c, list.Count, ct);
        var profiles = (await ProfilesOf(c, ct)).Where(p => p.Enabled).ToList();
        var results = new List<object>(); int added = 0, existed = 0;
        foreach (var item in list)
        {
            var title = item is JsonObject o ? Str(o, "title") : null;
            try
            {
                var facts = VacancyRules.Clean(Overlay(new VacancyFacts(), item as JsonObject ?? throw new ToolProblem("Each vacancy is an object.")));
                if (VacancyRules.Check(facts) is { } error) throw new ToolProblem(error);
                if (facts.Url is null || facts.Source is null) throw new ToolProblem("Give url and source, so the user can open the vacancy.");
                if (await VacancyRules.FindSame(db, c.UserId, facts, null, ct) is { } same)
                {
                    existed++;
                    results.Add(new { title, id = same.Id, saved = false, note = "already saved", status = same.Status.ToString() });
                    continue;
                }
                var v = new Vacancy { UserId = c.UserId, AddedBy = c.TokenName };
                VacancyRules.SetFacts(v, facts with { CheckedOn = facts.CheckedOn ?? DateOnly.FromDateTime(DateTime.UtcNow) });
                db.Vacancies.Add(v);
                db.VacancyEvents.Add(VacancyRules.Note(v, VacancyEventKind.Added, facts.Source, c.TokenName, byUser: false));
                Audit(c, "add_vacancies", "vacancy", v.Id, v.Title, "added");
                // Saved one by one, so the next in the list is compared with it too
                await db.SaveChangesAsync(ct);
                added++;
                var fit = JobFit.Best(v.Facts, profiles, DateTime.UtcNow);
                results.Add(new { title, id = v.Id, saved = true, fit = fit?.Group.ToString(), score = fit?.Score, profile = fit?.ProfileName });
            }
            catch (ToolProblem problem) { results.Add(new { title, saved = false, error = problem.Message }); }
        }
        return new { added, alreadySaved = existed, notAdded = list.Count - added - existed, results };
    }

    private async Task<object> UpdateVacancy(Caller c, JsonObject a, CancellationToken ct)
    {
        Require(c.Jobs, "work with vacancies");
        var v = await FindVacancy(c, a, ct);
        var status = EnumArg<VacancyStatus>(a, "status");
        var comment = Str(a, "comment");
        if (comment?.Length > VacancyRules.MaxComment) throw new ToolProblem($"A comment can be up to {VacancyRules.MaxComment} characters.");
        var changes = (JsonObject)a.DeepClone();
        foreach (var name in new[] { "id", "status", "comment" }) changes.Remove(name);
        var facts = VacancyRules.Clean(Overlay(v.Facts, changes));
        if (VacancyRules.Check(facts) is { } error) throw new ToolProblem(error);
        if (await VacancyRules.FindSame(db, c.UserId, facts, v.Id, ct) is not null) throw new ToolProblem("Another saved vacancy has the same link, or the same title and company.");
        var changed = VacancyRules.Changed(v.Facts, facts);

        if (changed.Count > 0)
        {
            VacancyRules.SetFacts(v, facts);
            db.VacancyEvents.Add(VacancyRules.Note(v, VacancyEventKind.Changed, string.Join(", ", changed), c.TokenName, byUser: false));
        }
        if (status is { } s && s != v.Status)
        {
            db.VacancyEvents.Add(VacancyRules.SetStatus(v, s, c.TokenName, byUser: false));
            changed.Add("status");
        }
        if (comment is not null)
        {
            db.VacancyEvents.Add(VacancyRules.Note(v, VacancyEventKind.Comment, comment, c.TokenName, byUser: false));
            changed.Add("comment");
        }
        if (changed.Count == 0) return new { saved = false, note = "Nothing to change." };
        await CheckDailyLimit(c, 1, ct);
        Audit(c, "update_vacancy", "vacancy", v.Id, v.Title, "updated: " + string.Join(", ", changed));
        await db.SaveChangesAsync(ct);
        return new { saved = true, id = v.Id, status = v.Status.ToString(), changed };
    }

    private async Task<object> ListCvs(Caller c, CancellationToken ct)
    {
        var closed = await db.JobCvs.CountAsync(x => x.UserId == c.UserId && !x.ForAssistants, ct);
        var open = await db.JobCvs.AsNoTracking().Where(x => x.UserId == c.UserId && x.ForAssistants).OrderByDescending(x => x.CreatedAt).ToListAsync(ct);
        return new
        {
            count = open.Count,
            note = closed == 0 ? open.Count == 0 ? "No CVs yet: the user adds them on the page Find job, My CVs." : null
                : $"{closed} more not opened to assistants: the user can do it on the page Find job, My CVs.",
            cvs = open.Select(x => new { id = x.Id, name = x.Name, addedAt = x.CreatedAt, text = CvText.Of(x) is { } text ? CvText.ForAssistants(text) : null }),
        };
    }

    private async Task<object> SaveApplication(Caller c, JsonObject a, CancellationToken ct)
    {
        Require(c.Jobs, "work with vacancies");
        var v = await FindVacancy(c, a, ct);
        var before = v.Application;
        var changes = (JsonObject)a.DeepClone();
        foreach (var name in new[] { "id", "applied", "replaceLetter" }) changes.Remove(name);
        foreach (var name in new[] { "cvName", "letterBy" }) if (changes.ContainsKey(name)) throw new ToolProblem($"{name} is filled in by Smart CRM.");
        var next = VacancyRules.Clean(Overlay(before, changes));
        if (next.Letter != before.Letter)
        {
            if (next.Letter?.Length > MaxDraftLetter) throw new ToolProblem($"A letter can be up to {MaxDraftLetter} characters.");
            if (before.AppliedOn is not null && before.Letter is not null) throw new ToolProblem("This letter was already sent: it stays as it was.");
            if (before.Letter is { } old)
            {
                if (BoolArg(a, "replaceLetter") != true) throw new ToolProblem("A letter is already there (get_vacancy shows it). Ask the user, then send replaceLetter = true.");
                if (old.Length > VacancyRules.MaxComment - 100) throw new ToolProblem("The letter there is too long to keep in the history: ask the user to change it himself.");
                db.VacancyEvents.Add(VacancyRules.Note(v, VacancyEventKind.Comment, "The letter before this change:\n" + old, c.TokenName, byUser: false));
            }
        }
        var (error, changed) = await VacancyApplications.SetAsync(db, v, next, BoolArg(a, "applied") == true, c.TokenName, byUser: false, ct);
        if (error is not null) throw new ToolProblem(error);
        if (changed.Count == 0) return new { saved = false, note = "Nothing to change." };
        await CheckDailyLimit(c, 1, ct);
        Audit(c, "save_application", "vacancy", v.Id, v.Title, "application: " + string.Join(", ", changed));
        await db.SaveChangesAsync(ct);
        return new
        {
            saved = true, id = v.Id, status = v.Status.ToString(), changed, application = JsonSerializer.SerializeToNode(v.Application, FactsJson.Options),
            note = changed.Contains("letter") ? "A draft: the user reads it in Find job, changes what he wants and sends it himself." : null,
        };
    }

    private async Task<Vacancy> FindVacancy(Caller c, JsonObject a, CancellationToken ct)
    {
        var id = GuidArg(a, "id") ?? throw new ToolProblem("Give the vacancy's id from list_vacancies.");
        return await db.Vacancies.FirstOrDefaultAsync(v => v.Id == id && v.UserId == c.UserId, ct) ?? throw new ToolProblem("No vacancy with that id: look it up with list_vacancies.");
    }

    private static T? EnumArg<T>(JsonObject a, string name) where T : struct, Enum =>
        Str(a, name) is not { } s ? null : Enum.GetNames<T>().Contains(s, StringComparer.OrdinalIgnoreCase) ? Enum.Parse<T>(s, ignoreCase: true)
            : throw new ToolProblem($"{name} must be one of: {string.Join(", ", Enum.GetNames<T>())}.");
}
