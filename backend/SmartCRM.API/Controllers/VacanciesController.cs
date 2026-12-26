using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Controllers;

/// <param name="Fit">Compared with the profile asked for, or with the one it suits best; null without profiles.</param>
public record VacancyDto(Guid Id, VacancyFacts Facts, VacancyStatus Status, VacancyApplication Application, string AddedBy, DateTime CreatedAt, DateTime UpdatedAt, Fit? Fit, VacancyReading Reading, bool ReadWanted, VacancyAnalysis Analysis, string? Verdict);
public record VacancyEventDto(Guid Id, VacancyEventKind Kind, string Text, string Author, bool ByUser, DateTime CreatedAt);
public record VacancyDetailsDto(VacancyDto Vacancy, List<Fit> Fits, List<VacancyEventDto> History);
public record VacancyStatusRequest(VacancyStatus Status);
public record VacancyCommentRequest(string? Text);
/// <param name="Applied">The user has just sent it: the status becomes Applied.</param>
public record SaveApplicationRequest(VacancyApplication Application, bool Applied = false);
/// <param name="UsedIn">In how many applications it was sent.</param>
public record JobCvDto(Guid Id, string Name, string FileName, int Size, DateTime CreatedAt, int UsedIn, bool ForAssistants);
/// <summary>Only what is given changes. An empty text = read it from the file again.</summary>
public record SaveCvRequest(string? Name = null, string? Text = null, bool? ForAssistants = null);
public record CvTextDto(string? Text);
/// <param name="NextSearchAt">By the schedule; null when it is off.</param>
public record JobProfileDto(Guid Id, string Name, bool Enabled, JobCriteria Criteria, JobSearchSettings Search, DateTime? LastSearchAt, DateTime? NextSearchAt, DateTime UpdatedAt);
/// <param name="Search">Null keeps the saved settings.</param>
public record SaveJobProfileRequest(string? Name, JobCriteria? Criteria, bool Enabled = true, JobSearchSettings? Search = null);
public record JobSearchRunDto(Guid Id, Guid ProfileId, string ProfileName, bool Manual, JobSearchReport Report, DateTime StartedAt);
public record VacancySourceDto(string Name, string About, string? Url);
/// <param name="MailBoards">Boards whose job alert emails are read.</param>
public record VacancySourcesDto(List<VacancySourceDto> Sources, bool MailConnected, IReadOnlyList<string> MailBoards, bool TelegramLinked, bool ReaderReady, bool WebReady, IReadOnlyList<string> WebSites);
public record ReadAllDto(int Waiting);
/// <param name="Ids">Only these; null = every one not read yet.</param>
public record ReadAllRequest(List<Guid>? Ids = null);
/// <param name="ProfileId">Compare with this profile; null = each with the one it suits best.</param>
/// <param name="Open">A vacancy a link leads to: shown first, whatever the filter; without a stage its own stage opens.</param>
public record FindVacanciesRequest(VacancyFilter? Filter = null, VacancyStage? Stage = null, Guid? ProfileId = null, Guid? Open = null, int Take = 50);
public record SourceCountDto(string Name, int Count);
/// <param name="Total">How many pass the filter; the list holds the first of them.</param>
/// <param name="Groups">How many of each group pass the rest of the filter.</param>
/// <param name="Recommended">How many of the short list pass the rest of the filter.</param>
public record VacancyPageDto(VacancyStage Stage, int Total, List<VacancyDto> Vacancies, Dictionary<string, int> Stages, Dictionary<string, int> Groups, List<SourceCountDto> Sources, List<string> Cities, int Waiting, int KeepDays, int Recommended);
public record KeepDaysDto(int Days);

/// <summary>
/// Find job: vacancies the user and his assistants collected, compared with his search profiles. Every user sees only his own.
/// Separate from Find work, which looks for orders and freelance projects.
/// </summary>
[ApiController]
[Route("api/vacancies")]
[Authorize]
public class VacanciesController(AppDbContext db, VacancySearch search, VacancyMail mail, WebVacancies web, VacancyReader reader, VacancyShelf shelf) : ControllerBase
{
    private const int MaxListed = 1000;
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)!;

    [HttpGet]
    public async Task<ActionResult<List<VacancyDto>>> List([FromQuery] Guid? profileId, CancellationToken ct)
    {
        var profiles = await Profiles(profileId, ct);
        if (profileId is not null && profiles.Count == 0) return NotFound();
        var list = await db.Vacancies.AsNoTracking().Where(v => v.UserId == UserId).OrderByDescending(v => v.CreatedAt).Take(MaxListed).ToListAsync(ct);
        return Sorted(list, profiles).ToList();
    }

    /// <summary>A page of the list with the user's filter, and the numbers for its buttons.</summary>
    [HttpPost("find")]
    public async Task<ActionResult<VacancyPageDto>> Find(FindVacanciesRequest r, CancellationToken ct)
    {
        var profiles = await Profiles(r.ProfileId, ct);
        if (r.ProfileId is not null && profiles.Count == 0) return NotFound();
        var filter = r.Filter ?? new VacancyFilter();
        if (filter.Days is < 0 or > 3650) return BadRequest(new { message = "The number of days is wrong." });
        var now = DateTime.UtcNow;
        var all = await shelf.AllAsync(UserId, ct);
        var linked = r.Open is { } open ? all.FirstOrDefault(v => v.Id == open) : null;
        var stage = r.Stage ?? (linked is null ? VacancyStage.Found : VacancyFilter.StageOf(linked));
        var here = all.Where(v => VacancyFilter.StageOf(v) == stage).ToList();
        var passed = here.Where(filter.Matcher(profiles.FirstOrDefault()?.Criteria, now)).Select(v => (V: v, Fit: JobFit.Best(v.Facts, profiles, now))).ToList();
        var groups = passed.Where(x => x.Fit is not null).CountBy(x => x.Fit!.Group.ToString()).ToDictionary();
        var recommended = passed.Count(x => x.Fit?.Recommended == true);
        // Without a profile there is nothing to recommend by, and what he applied for is not chosen any more
        if (filter.Recommended && stage == VacancyStage.Found && profiles.Count > 0) passed = passed.Where(x => x.Fit!.Recommended).ToList();
        if (filter.Groups.Count > 0) passed = passed.Where(x => x.Fit is { } f && filter.Groups.Contains(f.Group)).ToList();
        if (linked is not null && VacancyFilter.StageOf(linked) == stage && passed.All(x => x.V.Id != linked.Id)) passed.Add((linked, JobFit.Best(linked.Facts, profiles, now)));

        var sorted = passed.OrderByDescending(x => x.V.Id == linked?.Id);
        sorted = filter.Sort switch
        {
            VacancySort.Newest => sorted.ThenByDescending(x => VacancyFilter.Day(x.V)),
            // Different currencies are not compared: each stands together
            VacancySort.Pay => sorted.ThenBy(x => MonthlyPay(x.V.Facts) is null).ThenByDescending(x => x.V.Facts.Currency == filter.Currency).ThenBy(x => x.V.Facts.Currency).ThenByDescending(x => MonthlyPay(x.V.Facts)),
            _ => sorted,
        };
        var list = sorted.ThenByDescending(x => x.Fit?.Recommended).ThenByDescending(x => x.Fit is { Recommended: true } f ? f.Chances.Count : 0).ThenBy(x => x.Fit?.Group ?? FitGroup.Fits).ThenByDescending(x => x.Fit?.Score ?? 0).ThenByDescending(x => x.V.CreatedAt).ThenBy(x => x.V.Id)
            .Take(Math.Clamp(r.Take, 1, 500)).Select(x => ToDto(x.V, x.Fit)).ToList();
        return new VacancyPageDto(stage, passed.Count, list, all.CountBy(v => VacancyFilter.StageOf(v).ToString()).ToDictionary(), groups,
            here.Where(v => v.Facts.Source is not null).CountBy(v => v.Facts.Source!).OrderByDescending(x => x.Value).Take(30).Select(x => new SourceCountDto(x.Key, x.Value)).ToList(),
            here.Where(v => v.Facts.City is not null).SelectMany(v => v.Facts.City!.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)).CountBy(c => c).OrderByDescending(x => x.Value).Take(100).Select(x => x.Key).ToList(),
            all.Count(v => v.ReadWanted), await db.Users.Where(u => u.Id == UserId).Select(u => u.VacancyKeepDays).FirstOrDefaultAsync(ct), recommended);

        static decimal? MonthlyPay(VacancyFacts f) => (f.SalaryTo ?? f.SalaryFrom) is not { } pay || f.SalaryPer is not { } per ? null
            : per switch { PayPeriod.Hour => pay * (f.HoursPerWeek ?? 40) * 52 / 12, PayPeriod.Year => pay / 12, _ => pay };
    }

    /// <summary>After how many days a vacancy nobody touched is deleted; 0 = never.</summary>
    [HttpPut("keep-days")]
    public async Task<ActionResult<KeepDaysDto>> SetKeepDays(KeepDaysDto r, CancellationToken ct)
    {
        if (r.Days is < 0 or > VacancyRules.MaxKeepDays) return BadRequest(new { message = $"From 1 to {VacancyRules.MaxKeepDays} days, or 0 to keep everything." });
        await db.Users.Where(u => u.Id == UserId).ExecuteUpdateAsync(s => s.SetProperty(u => u.VacancyKeepDays, r.Days), ct);
        return r;
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<VacancyDetailsDto>> Get(Guid id, CancellationToken ct) =>
        await db.Vacancies.AsNoTracking().FirstOrDefaultAsync(v => v.Id == id && v.UserId == UserId, ct) is { } v ? await Details(v, ct) : NotFound();

    [HttpPost]
    public async Task<ActionResult<VacancyDetailsDto>> Create([FromBody] VacancyFacts facts, CancellationToken ct)
    {
        facts = VacancyRules.Clean(facts);
        if (VacancyRules.Check(facts) is { } error) return BadRequest(new { message = error });
        if (await VacancyRules.FindSame(db, UserId, facts, null, ct) is not null) return Conflict(new { message = "This vacancy is already in the list." });
        var author = await Author(ct);
        var v = new Vacancy { UserId = UserId, AddedBy = author };
        VacancyRules.SetFacts(v, facts);
        db.Vacancies.Add(v);
        db.VacancyEvents.Add(VacancyRules.Note(v, VacancyEventKind.Added, facts.Source ?? "", author, byUser: true));
        await db.SaveChangesAsync(ct);
        return await Details(v, ct);
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<VacancyDetailsDto>> Update(Guid id, [FromBody] VacancyFacts facts, CancellationToken ct)
    {
        if (await Own(id, ct) is not { } v) return NotFound();
        facts = VacancyRules.Clean(facts);
        if (VacancyRules.Check(facts) is { } error) return BadRequest(new { message = error });
        if (await VacancyRules.FindSame(db, UserId, facts, id, ct) is not null) return Conflict(new { message = "Another vacancy in the list has the same link, or the same title and company." });
        var changed = VacancyRules.Changed(v.Facts, facts);
        if (changed.Count > 0)
        {
            VacancyRules.SetFacts(v, facts);
            db.VacancyEvents.Add(VacancyRules.Note(v, VacancyEventKind.Changed, string.Join(", ", changed), await Author(ct), byUser: true));
            await db.SaveChangesAsync(ct);
        }
        return await Details(v, ct);
    }

    [HttpPost("{id:guid}/status")]
    public async Task<ActionResult<VacancyDetailsDto>> SetStatus(Guid id, VacancyStatusRequest r, CancellationToken ct)
    {
        if (!Enum.IsDefined(r.Status)) return BadRequest(new { message = "Unknown status." });
        if (await Own(id, ct) is not { } v) return NotFound();
        if (v.Status != r.Status)
        {
            db.VacancyEvents.Add(VacancyRules.SetStatus(v, r.Status, await Author(ct), byUser: true));
            await db.SaveChangesAsync(ct);
        }
        return await Details(v, ct);
    }

    /// <summary>A language model translates the vacancy and fills in what its text states. What is known already does not change.</summary>
    [HttpPost("{id:guid}/read")]
    public async Task<ActionResult<VacancyDetailsDto>> ReadText(Guid id, CancellationToken ct)
    {
        if (await Own(id, ct) is not { } v) return NotFound();
        if (!VacancyReader.HasText(v.Facts)) return BadRequest(new { message = "There is almost no text to read. Open the vacancy on its site, press Edit here and paste the text." });
        if (!reader.IsReady) return BadRequest(new { message = "No language model is set up on the server." });
        try { await reader.ReadAsync(v, ct); }
        catch (JobAnalysisException e) { return BadRequest(new { message = "Could not read the vacancy: " + e.Message + "." }); }
        return await Details(v, ct);
    }

    /// <summary>A language model weighs the vacancy for the user: strong and weak sides, what is missing, what to ask.</summary>
    [HttpPost("{id:guid}/analyze")]
    public async Task<ActionResult<VacancyDetailsDto>> Analyze(Guid id, CancellationToken ct)
    {
        if (await Own(id, ct) is not { } v) return NotFound();
        if (!VacancyReader.HasText(v.Facts)) return BadRequest(new { message = "There is almost no text to analyze. Open the vacancy on its site, press Edit here and paste the text." });
        if (!reader.IsReady) return BadRequest(new { message = "No language model is set up on the server." });
        try { await reader.AnalyzeAsync(v, ct); }
        catch (JobAnalysisException e) { return BadRequest(new { message = "Could not analyze the vacancy: " + e.Message + "." }); }
        return await Details(v, ct);
    }

    /// <summary>Puts open vacancies not read yet in the queue: they are read in the background, a couple a minute.</summary>
    [HttpPost("read-all")]
    public async Task<ActionResult<ReadAllDto>> ReadAll([FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] ReadAllRequest? r, CancellationToken ct)
    {
        if (!reader.IsReady) return BadRequest(new { message = "No language model is set up on the server." });
        VacancyStatus[] over = [VacancyStatus.Accepted, VacancyStatus.Refused, VacancyStatus.Skipped];
        var ids = r?.Ids;
        var list = await db.Vacancies.Where(v => v.UserId == UserId && !over.Contains(v.Status) && (ids == null || ids.Contains(v.Id))).ToListAsync(ct);
        foreach (var v in list.Where(v => !v.ReadWanted && v.Reading.At is null && !v.Facts.Closed && VacancyReader.HasText(v.Facts)))
        {
            v.ReadWanted = true;
            v.Reading = new();
        }
        await db.SaveChangesAsync(ct);
        return new ReadAllDto(await db.Vacancies.CountAsync(v => v.UserId == UserId && v.ReadWanted, ct));
    }

    [HttpPost("{id:guid}/comments")]
    public async Task<ActionResult<VacancyDetailsDto>> Comment(Guid id, VacancyCommentRequest r, CancellationToken ct)
    {
        var text = r.Text?.Trim() ?? "";
        if (text.Length is 0 or > VacancyRules.MaxComment) return BadRequest(new { message = $"Write a comment, up to {VacancyRules.MaxComment} characters." });
        if (await Own(id, ct) is not { } v) return NotFound();
        db.VacancyEvents.Add(VacancyRules.Note(v, VacancyEventKind.Comment, text, await Author(ct), byUser: true));
        await db.SaveChangesAsync(ct);
        return await Details(v, ct);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct) =>
        await db.Vacancies.Where(v => v.Id == id && v.UserId == UserId).ExecuteDeleteAsync(ct) > 0 ? NoContent() : NotFound();

    // ── The application ───────────────────────────────────────────

    /// <summary>Writes down what the user sent and when to do the next thing. Nothing is sent from here.</summary>
    [HttpPut("{id:guid}/application")]
    public async Task<ActionResult<VacancyDetailsDto>> SaveApplication(Guid id, SaveApplicationRequest r, CancellationToken ct)
    {
        if (await Own(id, ct) is not { } v) return NotFound();
        var (error, _) = await VacancyApplications.SetAsync(db, v, r.Application, r.Applied, await Author(ct), byUser: true, ct);
        if (error is not null) return BadRequest(new { message = error });
        await db.SaveChangesAsync(ct);
        return await Details(v, ct);
    }

    // ── CVs: the files are private, only their owner can read them ─

    [HttpGet("cvs")]
    public async Task<List<JobCvDto>> Cvs(CancellationToken ct)
    {
        var used = (await db.Vacancies.AsNoTracking().Where(v => v.UserId == UserId).Select(v => v.Application).ToListAsync(ct)).Where(a => a.CvId is not null).CountBy(a => a.CvId!.Value).ToDictionary();
        return (await db.JobCvs.AsNoTracking().Where(c => c.UserId == UserId).OrderByDescending(c => c.CreatedAt).Select(c => new { c.Id, c.Name, c.FileName, c.Size, c.CreatedAt, c.ForAssistants }).ToListAsync(ct))
            .Select(c => new JobCvDto(c.Id, c.Name, c.FileName, c.Size, c.CreatedAt, used.GetValueOrDefault(c.Id), c.ForAssistants)).ToList();
    }

    [HttpPost("cvs")]
    [RequestSizeLimit(VacancyRules.MaxCvBytes + 100_000)]
    public async Task<ActionResult<JobCvDto>> AddCv([FromForm] string? name, IFormFile? file, CancellationToken ct)
    {
        if (CvName(name) is not { } title) return BadRequest(new { message = "Name the CV, up to 100 characters." });
        if (file is null || file.Length is 0 or > VacancyRules.MaxCvBytes) return BadRequest(new { message = $"Choose a file up to {VacancyRules.MaxCvBytes / 1024 / 1024} MB." });
        if (await db.JobCvs.CountAsync(c => c.UserId == UserId, ct) >= VacancyRules.MaxCvs) return BadRequest(new { message = $"At most {VacancyRules.MaxCvs} CVs: delete one first." });
        using var memory = new MemoryStream();
        await file.CopyToAsync(memory, ct);
        var fileName = Path.GetFileName(file.FileName.Replace('\\', '/'));
        var content = memory.ToArray();
        if (fileName.Length > 200) return BadRequest(new { message = "The name of the file is too long." });
        if (VacancyRules.CvType(fileName, content) is null) return BadRequest(new { message = "The CV must be a PDF or a Word file (.docx, .doc)." });
        var cv = new JobCv { UserId = UserId, Name = title, FileName = fileName, Size = content.Length, Content = content };
        db.JobCvs.Add(cv);
        await db.SaveChangesAsync(ct);
        return new JobCvDto(cv.Id, cv.Name, cv.FileName, cv.Size, cv.CreatedAt, 0, false);
    }

    [HttpPut("cvs/{id:guid}")]
    public async Task<IActionResult> SaveCv(Guid id, SaveCvRequest r, CancellationToken ct)
    {
        if (r.Name is not null && CvName(r.Name) is null) return BadRequest(new { message = "Name the CV, up to 100 characters." });
        if (r.Text?.Length > CvText.Max) return BadRequest(new { message = $"The text can be up to {CvText.Max} characters." });
        if (await db.JobCvs.FirstOrDefaultAsync(c => c.Id == id && c.UserId == UserId, ct) is not { } cv) return NotFound();
        if (r.Name is not null) cv.Name = CvName(r.Name)!;
        if (r.Text is not null) cv.Text = string.IsNullOrWhiteSpace(r.Text) ? null : r.Text.Trim();
        cv.ForAssistants = r.ForAssistants ?? cv.ForAssistants;
        if (cv.ForAssistants && CvText.Of(cv) is null) return BadRequest(new { message = "The words of this file cannot be read. Paste the text of the CV first." });
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("cvs/{id:guid}/text")]
    public async Task<ActionResult<CvTextDto>> CvWords(Guid id, CancellationToken ct) =>
        await db.JobCvs.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id && c.UserId == UserId, ct) is { } cv ? new CvTextDto(CvText.Of(cv)) : NotFound();

    [HttpGet("cvs/{id:guid}/file")]
    public async Task<IActionResult> CvFile(Guid id, CancellationToken ct)
    {
        if (await db.JobCvs.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id && c.UserId == UserId, ct) is not { } cv) return NotFound();
        Response.Headers.CacheControl = "no-store";
        return File(cv.Content, VacancyRules.CvType(cv.FileName, cv.Content) ?? "application/octet-stream", cv.FileName);
    }

    /// <summary>Applications keep the name of the CV that was sent.</summary>
    [HttpDelete("cvs/{id:guid}")]
    public async Task<IActionResult> DeleteCv(Guid id, CancellationToken ct) =>
        await db.JobCvs.Where(c => c.Id == id && c.UserId == UserId).ExecuteDeleteAsync(ct) > 0 ? NoContent() : NotFound();

    private static string? CvName(string? name) => name?.Trim() is { Length: > 0 and <= 100 } n ? n : null;

    // ── Search profiles ───────────────────────────────────────────

    [HttpGet("profiles")]
    public async Task<List<JobProfileDto>> ListProfiles(CancellationToken ct) =>
        (await db.JobProfiles.AsNoTracking().Where(p => p.UserId == UserId).OrderBy(p => p.CreatedAt).ToListAsync(ct)).Select(ToDto).ToList();

    [HttpPost("profiles")]
    public async Task<ActionResult<JobProfileDto>> CreateProfile(SaveJobProfileRequest r, CancellationToken ct)
    {
        if (await db.JobProfiles.CountAsync(p => p.UserId == UserId, ct) >= VacancyRules.MaxProfiles) return BadRequest(new { message = $"At most {VacancyRules.MaxProfiles} profiles." });
        var p = new JobProfile { UserId = UserId };
        db.JobProfiles.Add(p);
        return await SaveProfile(p, r, ct);
    }

    [HttpPut("profiles/{id:guid}")]
    public async Task<ActionResult<JobProfileDto>> UpdateProfile(Guid id, SaveJobProfileRequest r, CancellationToken ct) =>
        await db.JobProfiles.FirstOrDefaultAsync(p => p.Id == id && p.UserId == UserId, ct) is { } p ? await SaveProfile(p, r, ct) : NotFound();

    [HttpDelete("profiles/{id:guid}")]
    public async Task<IActionResult> DeleteProfile(Guid id, CancellationToken ct) =>
        await db.JobProfiles.Where(p => p.Id == id && p.UserId == UserId).ExecuteDeleteAsync(ct) > 0 ? NoContent() : NotFound();

    private async Task<ActionResult<JobProfileDto>> SaveProfile(JobProfile p, SaveJobProfileRequest r, CancellationToken ct)
    {
        var name = r.Name?.Trim() ?? "";
        var criteria = VacancyRules.Clean(r.Criteria ?? new JobCriteria());
        if (VacancyRules.Check(name, criteria) is { } error) return BadRequest(new { message = error });
        var settings = VacancyRules.Clean(r.Search ?? p.Search);
        if (VacancyRules.Check(settings) is { } wrong) return BadRequest(new { message = wrong });
        (p.Name, p.Criteria, p.Search, p.Enabled, p.UpdatedAt) = (name, criteria, settings, r.Enabled, DateTime.UtcNow);
        await db.SaveChangesAsync(ct);
        return ToDto(p);
    }

    // ── Search ────────────────────────────────────────────────────

    /// <summary>Searches now, also when the schedule or the profile is off.</summary>
    [HttpPost("profiles/{id:guid}/search")]
    public async Task<ActionResult<JobSearchRunDto>> Search(Guid id, CancellationToken ct) =>
        await db.JobProfiles.AnyAsync(p => p.Id == id && p.UserId == UserId, ct) ? ToDto(await search.RunAsync(id, manual: true, DateTime.UtcNow, ct)) : NotFound();

    [HttpGet("searches")]
    public async Task<List<JobSearchRunDto>> Searches(CancellationToken ct) =>
        (await db.JobSearchRuns.AsNoTracking().Where(r => r.UserId == UserId).OrderByDescending(r => r.StartedAt).Take(50).ToListAsync(ct)).Select(ToDto).ToList();

    [HttpGet("sources")]
    public async Task<VacancySourcesDto> Sources(CancellationToken ct) => new(
        [.. VacancySources.All.Select(s => new VacancySourceDto(s.Name, s.About, $"https://{s.Host}")), new(VacancySources.Mail, "Vacancies that job boards send to your mailbox", null), new(VacancySources.Web, "Vacancies a search engine knows", null)],
        await mail.IsConnected(UserId, ct), VacancyMailParser.Names, await db.Users.AnyAsync(u => u.Id == UserId && u.TelegramChatId != null, ct), reader.IsReady, web.IsReady, WebVacancies.Names);

    // ── Shared ────────────────────────────────────────────────────

    /// <summary>What fits first, then what to clarify; inside each the higher score, then the newer.</summary>
    public static IEnumerable<VacancyDto> Sorted(IEnumerable<Vacancy> list, List<JobProfile> profiles)
    {
        var now = DateTime.UtcNow;
        return list.Select(v => ToDto(v, JobFit.Best(v.Facts, profiles, now)))
            .OrderByDescending(v => v.Fit?.Recommended).ThenByDescending(v => v.Fit is { Recommended: true } f ? f.Chances.Count : 0).ThenBy(v => v.Fit?.Group ?? FitGroup.Fits).ThenByDescending(v => v.Fit?.Score ?? 0).ThenByDescending(v => v.CreatedAt);
    }

    private Task<List<JobProfile>> Profiles(Guid? id, CancellationToken ct) =>
        db.JobProfiles.AsNoTracking().Where(p => p.UserId == UserId && (id == null ? p.Enabled : p.Id == id)).OrderBy(p => p.CreatedAt).ToListAsync(ct);

    private Task<Vacancy?> Own(Guid id, CancellationToken ct) => db.Vacancies.FirstOrDefaultAsync(v => v.Id == id && v.UserId == UserId, ct);

    private async Task<VacancyDetailsDto> Details(Vacancy v, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var profiles = await Profiles(null, ct);
        var history = await db.VacancyEvents.AsNoTracking().Where(e => e.VacancyId == v.Id).OrderByDescending(e => e.CreatedAt).Take(200)
            .Select(e => new VacancyEventDto(e.Id, e.Kind, e.Text, e.AuthorName, e.ByUser, e.CreatedAt)).ToListAsync(ct);
        return new(ToDto(v, JobFit.Best(v.Facts, profiles, now)), profiles.Select(p => JobFit.Evaluate(v.Facts, p, now)).ToList(), history);
    }

    private async Task<string> Author(CancellationToken ct)
    {
        var name = await db.Users.Where(u => u.Id == UserId).Select(u => u.FullName).FirstOrDefaultAsync(ct);
        return string.IsNullOrWhiteSpace(name) ? "User" : name.Length > 100 ? name[..100] : name;
    }

    private static VacancyDto ToDto(Vacancy v, Fit? fit) => new(v.Id, v.Facts, v.Status, v.Application, v.AddedBy, v.CreatedAt, v.UpdatedAt, fit, v.Reading, v.ReadWanted, v.Analysis, VacancyAnalysisPrompt.Verdict(v.Analysis, fit));
    private static JobProfileDto ToDto(JobProfile p) => new(p.Id, p.Name, p.Enabled, p.Criteria, p.Search, p.LastSearchAt, VacancySearch.NextAt(p, DateTime.UtcNow), p.UpdatedAt);
    private static JobSearchRunDto ToDto(JobSearchRun r) => new(r.Id, r.ProfileId, r.ProfileName, r.Manual, r.Report, r.StartedAt);
}
