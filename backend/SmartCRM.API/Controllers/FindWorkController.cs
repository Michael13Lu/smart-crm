using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Mapping;
using SmartCRM.API.Services;
using SmartCRM.Core.Domain;
using SmartCRM.Core.Entities;
using SmartCRM.Core.Interfaces;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Controllers;

public record JobLeadDto(
    Guid Id, string Source, string Url, string Title, string? Description, string? Skills,
    string BudgetType, decimal? BudgetMin, decimal? BudgetMax, string Currency, decimal? BudgetUsd, string BudgetText,
    int? BidCount, decimal? AverageBid, DateTime PostedAt, DateTime FoundAt,
    int Score, string? ScoreReasons, JobLeadStatus Status, DateTime? NotifiedAt, Guid? ProjectId,
    string? FullText = null, JobAnalysis? Analysis = null, DateTime? AnalyzedAt = null, bool DescriptionIsFull = false,
    ClientLetter? Letter = null, DateTime? LetterAt = null,
    ListingState? ListingState = null, DateTime? ListingChangedAt = null);

/// <summary><paramref name="FullText"/>: the listing text from the platform page; empty uses the saved one or the alert's text.</summary>
public record AnalyzeJobLeadRequest(string? FullText);

/// <summary>
/// <paramref name="Questions"/>: what to ask, one each (the check's questions, edited by the user);
/// <paramref name="Language"/>: "auto" (the listing's language), "en", "ru" or "he";
/// <paramref name="Note"/>: what to mention about the user (similar work, availability), optional.
/// </summary>
public record WriteLetterRequest(IReadOnlyList<string>? Questions, string? Language, string? Note);

/// <summary><paramref name="Text"/>: the letter as the user sent it (edited on the screen); empty uses the drafted one.</summary>
public record LetterSentRequest(string? Text);

public record FindWorkSettingsDto(
    bool Enabled, string Skills, string Keywords, string StopWords,
    decimal MinBudgetUsd, decimal MinHourlyUsd, int MaxBids, int MaxAgeHours,
    bool NotifyTelegram, int NotifyMinScore,
    DateTime? LastRunAt, string? LastRunSummary, string? LastError);

public record SaveFindWorkSettingsRequest(
    bool Enabled, string Skills, string? Keywords, string? StopWords,
    decimal MinBudgetUsd, decimal MinHourlyUsd, int MaxBids, int MaxAgeHours,
    bool NotifyTelegram, int NotifyMinScore);

public record UpdateJobLeadRequest(JobLeadStatus Status);

/// <summary>A provider of models for "Check the order". <paramref name="Models"/>: what its key can use now (empty without a key).</summary>
public record AnalysisProviderDto(string Id, string Name, bool Configured, string KeyVariable, string DefaultModel, IReadOnlyList<string> Models);

/// <summary>
/// The user's models for "Check the order". <paramref name="Model"/> / <paramref name="FallbackModel"/>: null = the default.
/// <paramref name="Configured"/>, <paramref name="DefaultModel"/> and <paramref name="Models"/> are those of the chosen
/// <paramref name="Provider"/>; <paramref name="Language"/> is "ru", "en" or "he".
/// </summary>
public record AnalysisSettingsDto(
    bool Configured, string? Model, bool UseFallback, string? FallbackModel,
    string DefaultModel, string? DefaultFallbackModel, IReadOnlyList<string> Models,
    string Provider, string? FallbackProvider, string? DefaultFallbackProvider, string Language,
    IReadOnlyList<AnalysisProviderDto> Providers);

/// <summary>
/// Empty model or fallback model: the default. Empty <paramref name="Provider"/>: Groq; empty <paramref name="FallbackProvider"/>:
/// the main model's provider; empty <paramref name="Language"/>: keeps the saved one.
/// </summary>
public record SaveAnalysisSettingsRequest(
    string? Model, bool UseFallback, string? FallbackModel,
    string? Provider = null, string? FallbackProvider = null, string? Language = null);

/// <summary>The user's job-alert mailbox. The password is never sent back: only whether one is saved.</summary>
public record JobMailboxDto(
    bool Connected, string? Address, bool Enabled, bool HasPassword, bool ServerReady,
    DateTime? LastCheckedAt, string? LastResult, string? LastError);

/// <summary><paramref name="AppPassword"/>: empty keeps the saved one.</summary>
public record SaveJobMailboxRequest(string Address, string? AppPassword, bool Enabled);

/// <summary>
/// Client search ("Find work"): listings found on freelance platforms and in the user's job-alert mailbox,
/// their status, turning one into an order, the search settings and the mailbox.
/// Everything here is the signed-in user's own: nobody, an admin included, sees another user's listings or mailbox.
/// </summary>
[ApiController]
[Route("api/find-work")]
[Authorize]
public class FindWorkController(
    AppDbContext db, LeadSearchService search, IActivityLogRepository activity, SecretBox secrets, JobAnalyzers analyzers,
    ILogger<FindWorkController> log)
    : ControllerBase
{
    private string CurrentUserId =>
        User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)
        ?? throw new UnauthorizedAccessException();

    /// <summary>
    /// Found listings. Without a status: everything except skipped.
    /// <paramref name="search"/>: every word must appear in the title, description or skills (any case).
    /// <paramref name="source"/>: one platform only ("Freelancer.com", "Himalayas"…).
    /// <paramref name="sort"/>: "found" (default, newest found first), "posted" (newest on the platform first),
    /// "score" (best first), "bids" (fewest bids first, platforms that do not show bids last),
    /// "budget" (fixed budgets, largest first, then monthly pay, then hourly rates).
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<JobLeadDto>>> GetAll(
        [FromQuery] string? status, [FromQuery] string? search, [FromQuery] string? sort, [FromQuery] string? source,
        [FromQuery] int limit = 200)
    {
        var query = Mine().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(source)) query = query.Where(l => l.Source == source);
        if (!string.IsNullOrEmpty(status) && Enum.TryParse<JobLeadStatus>(status, true, out var s))
            query = query.Where(l => l.Status == s);
        else
            query = query.Where(l => l.Status != JobLeadStatus.Skipped);

        foreach (var word in (search ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(10))
        {
            // Escaped, so "50%" and "my_app" are searched as typed (without an escape character Npgsql sends ESCAPE '')
            var q = "%" + word.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_") + "%";
            query = query.Where(l => EF.Functions.ILike(l.Title, q, @"\")
                                     || (l.Description != null && EF.Functions.ILike(l.Description, q, @"\"))
                                     || (l.Skills != null && EF.Functions.ILike(l.Skills, q, @"\")));
        }

        IOrderedQueryable<JobLead> ordered = sort?.ToLowerInvariant() switch
        {
            "posted" => query.OrderByDescending(l => l.PostedAt),
            "score" => query.OrderByDescending(l => l.Score).ThenByDescending(l => l.PostedAt),
            "bids" => query.OrderBy(l => l.BidCount == null).ThenBy(l => l.BidCount).ThenByDescending(l => l.PostedAt),
            // $25/h, $4,000/month and $1,500 fixed are not comparable: fixed first, then monthly, then hourly, no budget last
            "budget" => query.OrderBy(l => l.BudgetUsd == null)
                .ThenBy(l => l.BudgetType == "fixed" ? 0 : l.BudgetType == "monthly" ? 1 : 2)
                .ThenByDescending(l => l.BudgetUsd).ThenByDescending(l => l.PostedAt),
            _ => query.OrderByDescending(l => l.FoundAt).ThenByDescending(l => l.Score),
        };
        var list = await ordered.Take(Math.Clamp(limit, 1, 500)).ToListAsync();
        return Ok(list.Select(ToDto));
    }

    [HttpPatch("{id:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<JobLeadDto>> Update(Guid id, [FromBody] UpdateJobLeadRequest r)
    {
        var lead = await Mine().FirstOrDefaultAsync(l => l.Id == id);
        if (lead is null) return NotFound();
        lead.Status = r.Status;
        lead.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return Ok(ToDto(lead));
    }

    /// <summary>
    /// "Check the order": a language model reads the listing (best with the full text pasted from the platform page)
    /// and says whether the price is real for the work, how likely a dispute is and whether to take it.
    /// Runs only on this request; the pasted text and the answer are kept on the listing.
    /// </summary>
    [HttpPost("{id:guid}/analyze")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<JobLeadDto>> Analyze(Guid id, [FromBody] AnalyzeJobLeadRequest? r, CancellationToken ct)
    {
        var lead = await Mine().FirstOrDefaultAsync(l => l.Id == id, ct);
        if (lead is null) return NotFound();
        if (!analyzers.All.Any(a => a.IsConfigured))
            return BadRequest(new { message = $"The order check is not set up on the server yet: an administrator adds {string.Join(" or ", analyzers.All.Select(a => a.KeyVariable))} in the hosting settings." });

        var pasted = r?.FullText?.Trim();
        if (pasted is { Length: > JobAnalysisPrompt.MaxFullText })
            return BadRequest(new { message = $"The text is too long (over {JobAnalysisPrompt.MaxFullText:N0} characters): paste only the job description." });
        if (!string.IsNullOrEmpty(pasted)) lead.FullText = pasted;

        var settings = await search.GetSettingsAsync(CurrentUserId, ct);
        var input = new JobAnalysisInput(lead.Source, lead.Url, lead.Title, LeadSearchService.Budget(lead), lead.BidCount,
            lead.PostedAt, lead.Description, lead.FullText, LeadScorer.Lines(settings.Skills), DateTime.UtcNow,
            new JobBudget(lead.BudgetType, lead.BudgetMin, lead.BudgetMax, lead.Currency,
                // The platform's rate, as it converted the upper budget; job boards: the CRM's rough rates
                lead.BudgetUsd is { } usd && (lead.BudgetMax ?? lead.BudgetMin) is { } top and > 0 ? usd / top : JobBoards.UsdRate(lead.Currency)),
            JobAnalysisLanguages.Of(settings.AnalysisLanguage), DescriptionIsFull(lead));
        var (main, fallback) = await Models(settings, ct);
        try
        {
            var result = await JobAnalysisModels.RunAsync(input, main, fallback, log, ct);
            lead.Analysis = JsonSerializer.Serialize(result, StoredJson);
            lead.AnalyzedAt = DateTime.UtcNow;
        }
        catch (JobAnalysisException ex)
        {
            await db.SaveChangesAsync(ct); // the pasted text is kept for the next try
            return BadRequest(new { message = "Order check failed: " + ex.Message + "." });
        }
        lead.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return Ok(ToDto(lead));
    }

    /// <summary>
    /// "Letter to the client": a language model drafts a first message with the user's questions, in the listing's
    /// language or the one chosen, with the same models as the check. Nothing is sent: the user copies it to the platform.
    /// </summary>
    [HttpPost("{id:guid}/letter")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<JobLeadDto>> WriteLetter(Guid id, [FromBody] WriteLetterRequest r, CancellationToken ct)
    {
        var lead = await Mine().FirstOrDefaultAsync(l => l.Id == id, ct);
        if (lead is null) return NotFound();
        if (!analyzers.All.Any(a => a.IsConfigured))
            return BadRequest(new { message = $"Letters are not set up on the server yet: an administrator adds {string.Join(" or ", analyzers.All.Select(a => a.KeyVariable))} in the hosting settings." });

        var questions = (r.Questions ?? []).Select(q => q?.Trim() ?? "").Where(q => q.Length > 0).ToList();
        if (questions.Count == 0) return BadRequest(new { message = "Add at least one question for the client." });
        if (questions.Count > ClientLetterPrompt.MaxQuestions)
            return BadRequest(new { message = $"At most {ClientLetterPrompt.MaxQuestions} questions: a client answers a short list." });
        if (questions.Any(q => q.Length > ClientLetterPrompt.MaxQuestion))
            return BadRequest(new { message = $"A question is longer than {ClientLetterPrompt.MaxQuestion} characters: make it shorter." });
        var language = string.IsNullOrWhiteSpace(r.Language) ? ClientLetterPrompt.Auto : r.Language.Trim();
        if (!ClientLetterPrompt.Languages.ContainsKey(language))
            return BadRequest(new { message = "Choose the listing's language, English, Russian or Hebrew." });
        var note = r.Note?.Trim();
        if (note is { Length: > ClientLetterPrompt.MaxNote })
            return BadRequest(new { message = $"The note is longer than {ClientLetterPrompt.MaxNote:N0} characters." });

        var settings = await search.GetSettingsAsync(CurrentUserId, ct);
        var sender = await db.Users.AsNoTracking().Where(u => u.Id == CurrentUserId).Select(u => u.FullName).FirstOrDefaultAsync(ct) ?? "";
        var analysis = ReadAnalysis(lead.Analysis);
        var input = new ClientLetterInput(lead.Source, lead.Title, lead.FullText ?? lead.Description, analysis?.Brief ?? analysis?.Summary,
            questions, analysis?.HiddenRequirements ?? [], LeadScorer.Lines(settings.Skills), sender.Trim(), language,
            string.IsNullOrEmpty(note) ? null : note);
        var (main, fallback) = await Models(settings, ct);
        try
        {
            var (text, by, from, reason) = await JobAnalysisModels.AskAsync(
                m => m.Analyzer.WriteLetterAsync(input, m.Model, ct), main, fallback, log, "Client letter");
            var letter = new ClientLetter(text, language, by.Model, by.Analyzer.Provider, from, reason,
                ClientLetterPrompt.Warnings(text, input.Note), questions);
            lead.Letter = JsonSerializer.Serialize(letter, StoredJson);
            lead.LetterAt = DateTime.UtcNow;
        }
        catch (JobAnalysisException ex)
        {
            return BadRequest(new { message = "The letter could not be written: " + ex.Message + "." });
        }
        lead.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return Ok(ToDto(lead));
    }

    /// <summary>The user's models for "Check the order" and the models the server's key can use.</summary>
    [HttpGet("analysis-settings")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<AnalysisSettingsDto>> GetAnalysisSettings(CancellationToken ct) =>
        Ok(await AnalysisSettings(await search.GetSettingsAsync(CurrentUserId, ct), ct));

    /// <summary>
    /// Chooses the provider, the model, the fallback and the language. A provider without its key, or a model its key
    /// cannot use (when the list is known), is refused.
    /// </summary>
    [HttpPut("analysis-settings")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<AnalysisSettingsDto>> SaveAnalysisSettings([FromBody] SaveAnalysisSettingsRequest r, CancellationToken ct)
    {
        static string? Clean(string? x) => string.IsNullOrWhiteSpace(x) ? null : x.Trim();
        var model = Clean(r.Model);
        var fallback = Clean(r.FallbackModel);
        var language = Clean(r.Language);
        if (language is not null && !JobAnalysisLanguages.Names.ContainsKey(language))
            return BadRequest(new { message = "Choose Russian, English or Hebrew." });

        var provider = analyzers.Find(Clean(r.Provider));
        if (provider is null) return BadRequest(new { message = "Unknown provider: choose one from the list." });
        var fallbackProvider = fallback is null ? null : analyzers.Find(Clean(r.FallbackProvider) ?? provider.Provider);
        if (fallback is not null && fallbackProvider is null) return BadRequest(new { message = "Unknown provider of the fallback model." });

        foreach (var (p, m) in new[] { (provider, model), (fallbackProvider, fallback) })
        {
            if (p is null) continue;
            if (!p.IsConfigured && (m is not null || p == provider))
                return BadRequest(new { message = $"{p.Name} is not set up on the server yet: an administrator adds {p.KeyVariable} in the hosting settings." });
            if (m is null) continue;
            if (!JobAnalysisModels.IsValidId(m))
                return BadRequest(new { message = $"“{(m.Length > 40 ? m[..40] + "…" : m)}” is not a model name." });
            var available = await p.ModelsAsync(ct);
            if (available.Count > 0 && !available.Contains(m))
                return BadRequest(new { message = $"{p.Name} does not offer the model {m} now: choose one from the list." });
        }
        if (fallback is not null && fallbackProvider == provider && fallback == (model ?? provider.DefaultModel))
            return BadRequest(new { message = "The fallback model must differ from the main one." });

        var s = await search.GetSettingsAsync(CurrentUserId, ct);
        s.AnalysisProvider = provider.Provider == JobAnalyzers.DefaultProvider ? null : provider.Provider;
        s.AnalysisModel = model;
        s.AnalysisUseFallback = r.UseFallback;
        s.AnalysisFallbackProvider = fallbackProvider?.Provider;
        s.AnalysisFallbackModel = fallback;
        if (language is not null) s.AnalysisLanguage = language == JobAnalysisLanguages.Default ? null : language;
        await db.SaveChangesAsync(ct);
        return Ok(await AnalysisSettings(s, ct));
    }

    /// <summary>The user's main model and the fallback one (null when the fallback is off or there is none).</summary>
    private async Task<(ModelChoice Main, ModelChoice? Fallback)> Models(LeadSearchSettings s, CancellationToken ct)
    {
        var provider = analyzers.Find(s.AnalysisProvider) ?? analyzers.Default;
        var main = new ModelChoice(provider, s.AnalysisModel ?? provider.DefaultModel);
        if (!s.AnalysisUseFallback) return (main, null);
        if (s.AnalysisFallbackModel is { } model && analyzers.Find(s.AnalysisFallbackProvider ?? provider.Provider) is { } fallbackProvider)
            return (main, new ModelChoice(fallbackProvider, model));
        return (main, await JobAnalysisModels.AutomaticFallback(analyzers, main, ct));
    }

    private async Task<AnalysisSettingsDto> AnalysisSettings(LeadSearchSettings s, CancellationToken ct)
    {
        var providers = new List<AnalysisProviderDto>();
        foreach (var a in analyzers.All)
            providers.Add(new(a.Provider, a.Name, a.IsConfigured, a.KeyVariable, a.DefaultModel, await a.ModelsAsync(ct)));
        var main = analyzers.Find(s.AnalysisProvider) ?? analyzers.Default;
        var mainDto = providers.Single(p => p.Id == main.Provider);
        var automatic = await JobAnalysisModels.AutomaticFallback(analyzers, new ModelChoice(main, s.AnalysisModel ?? main.DefaultModel), ct);
        return new(main.IsConfigured, s.AnalysisModel, s.AnalysisUseFallback, s.AnalysisFallbackModel,
            main.DefaultModel, automatic?.Model, mainDto.Models,
            main.Provider, s.AnalysisFallbackModel is null ? null : s.AnalysisFallbackProvider ?? main.Provider,
            automatic?.Analyzer.Provider, JobAnalysisLanguages.Of(s.AnalysisLanguage), providers);
    }

    /// <summary>Creates an order in "Found" from the listing (once) and returns its id.</summary>
    [HttpPost("{id:guid}/order")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<JobLeadDto>> CreateOrder(Guid id)
    {
        var lead = await Mine().FirstOrDefaultAsync(l => l.Id == id);
        if (lead is null) return NotFound();
        if (lead.ProjectId is { } existing && await db.Projects.AnyAsync(p => p.Id == existing && p.OwnerId == CurrentUserId))
            return Ok(ToDto(lead));

        var now = DateTime.UtcNow;
        var p = NewOrder(lead, ProjectStatus.Found, now);
        var reminders = ProjectWorkflow.SyncReminders(p, p.Reminders);
        db.Reminders.AddRange(reminders.Added);

        if (lead.Status == JobLeadStatus.New) lead.Status = JobLeadStatus.Interesting;
        lead.UpdatedAt = now;
        await db.SaveChangesAsync();
        await activity.LogAsync("Created project from client search", EntityType.Project, p.Id, p.Title, CurrentUserId);
        return Ok(ToDto(lead));
    }

    /// <summary>
    /// "I sent the letter": the user sent the letter on the platform himself; the CRM only records it. The listing's
    /// order (created now if there is none) moves to "Bid sent" with a follow-up reminder, the letter goes into its
    /// journal and its questions into the order's questions; the listing becomes "Applied".
    /// </summary>
    [HttpPost("{id:guid}/letter/sent")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<JobLeadDto>> LetterSent(Guid id, [FromBody] LetterSentRequest? r, CancellationToken ct)
    {
        var lead = await Mine().FirstOrDefaultAsync(l => l.Id == id, ct);
        if (lead is null) return NotFound();
        var letter = ReadLetter(lead.Letter);
        var text = r?.Text?.Trim() is { Length: > 0 } edited ? edited : letter?.Text;
        if (string.IsNullOrEmpty(text)) return BadRequest(new { message = "Write the letter first, or paste the text you sent." });
        if (text.Length > ClientLetterPrompt.MaxLetter)
            return BadRequest(new { message = $"The letter is longer than {ClientLetterPrompt.MaxLetter:N0} characters." });

        var now = DateTime.UtcNow;
        var p = lead.ProjectId is { } pid
            ? await db.Projects.Include(x => x.Reminders).Include(x => x.Questions)
                .FirstOrDefaultAsync(x => x.Id == pid && x.OwnerId == CurrentUserId, ct)
            : null;
        if (p is null) p = NewOrder(lead, ProjectStatus.BidSent, now);
        else if (p.Status is ProjectStatus.Found or ProjectStatus.Clarifying)
        {
            var old = p.Status;
            ProjectWorkflow.ApplyStatus(p, ProjectStatus.BidSent, now);
            AddLog(p, LogEntryType.StatusChange, $"Status: {ProjectMapper.StatusLabel(old)} → {ProjectMapper.StatusLabel(p.Status)}", now);
        }
        if (p.Status == ProjectStatus.BidSent) p.NextAction = "Wait for the client's answer; follow up if there is none";

        AddLog(p, LogEntryType.Note, $"Letter sent to the client on {lead.Source}", now, text);
        foreach (var q in letter?.Questions ?? [])
        {
            var question = q.Length > 1000 ? q[..999] + "…" : q;
            if (p.Questions.All(x => x.Text != question))
            {
                var added = new ProjectQuestion { ProjectId = p.Id, Text = question, AskedAt = now };
                p.Questions.Add(added);
                db.ProjectQuestions.Add(added);
            }
        }
        var reminders = ProjectWorkflow.SyncReminders(p, p.Reminders);
        db.Reminders.RemoveRange(reminders.Removed);
        db.Reminders.AddRange(reminders.Added);
        p.UpdatedAt = now;

        lead.Status = JobLeadStatus.Applied;
        lead.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
        await activity.LogAsync("Sent a letter to the client", EntityType.Project, p.Id, p.Title, CurrentUserId);
        return Ok(ToDto(lead));
    }

    /// <summary>A new order from the listing, in <paramref name="status"/>, with the first line of its history.</summary>
    private Project NewOrder(JobLead lead, ProjectStatus status, DateTime now)
    {
        var p = new Project
        {
            OwnerId = CurrentUserId,
            Title = lead.Title,
            Requirements = lead.Description,
            NextAction = "Read the brief, check the client, decide on a bid",
            Platform = lead.Source,
            ProjectUrl = lead.Url,
            Technologies = lead.Skills is { Length: > 500 } t ? t[..499] + "…" : lead.Skills,
            Currency = lead.Currency.Length == 3 ? lead.Currency : "USD",
            ClientBudget = lead.BudgetMin ?? lead.BudgetMax,
            ClientBudgetMax = lead.BudgetMin.HasValue ? lead.BudgetMax : null,
        };
        ProjectWorkflow.ApplyStatus(p, status, now);
        db.Projects.Add(p);
        AddLog(p, LogEntryType.StatusChange, $"Card created from client search ({lead.Source}) — {ProjectMapper.StatusLabel(status)}", now);
        lead.ProjectId = p.Id;
        return p;
    }

    private void AddLog(Project p, LogEntryType type, string summary, DateTime now, string? details = null) =>
        db.ProjectLogEntries.Add(new ProjectLogEntry
        {
            ProjectId = p.Id,
            Type = type,
            Date = now,
            Summary = summary.Length > 500 ? summary[..497] + "…" : summary,
            Details = details,
            CreatedById = CurrentUserId,
        });

    /// <summary>Platforms that have listings, for the filter.</summary>
    [HttpGet("sources")]
    public async Task<ActionResult<IEnumerable<string>>> GetSources() =>
        Ok(await Mine().Select(l => l.Source).Distinct().OrderBy(s => s).ToListAsync());

    [HttpGet("settings")]
    public async Task<ActionResult<FindWorkSettingsDto>> GetSettings() => Ok(ToDto(await search.GetSettingsAsync(CurrentUserId)));

    [HttpPut("settings")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<FindWorkSettingsDto>> SaveSettings([FromBody] SaveFindWorkSettingsRequest r)
    {
        var skills = LeadScorer.Lines(r.Skills);
        if (skills.Count == 0) return BadRequest(new { message = "Add at least one skill to search in." });
        if (r.MinBudgetUsd < 0 || r.MinHourlyUsd < 0) return BadRequest(new { message = "Budgets cannot be negative." });
        if (r.MaxBids is < 1 or > 1000) return BadRequest(new { message = "Max bids must be between 1 and 1000." });
        if (r.MaxAgeHours is < 1 or > 720) return BadRequest(new { message = "Max age must be between 1 and 720 hours." });
        if (r.NotifyMinScore is < 0 or > 100) return BadRequest(new { message = "Telegram score must be between 0 and 100." });

        var s = await search.GetSettingsAsync(CurrentUserId);
        s.Enabled = r.Enabled;
        s.Skills = Join(skills, 2000);
        s.Keywords = Join(LeadScorer.Lines(r.Keywords), 2000);
        s.StopWords = Join(LeadScorer.Lines(r.StopWords), 2000);
        s.MinBudgetUsd = r.MinBudgetUsd;
        s.MinHourlyUsd = r.MinHourlyUsd;
        s.MaxBids = r.MaxBids;
        s.MaxAgeHours = r.MaxAgeHours;
        s.NotifyTelegram = r.NotifyTelegram;
        s.NotifyMinScore = r.NotifyMinScore;
        await db.SaveChangesAsync();
        return Ok(ToDto(s));
    }

    /// <summary>Runs the user's search now (even when their automatic search is off), their mailbox included.</summary>
    [HttpPost("run")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<LeadSearchRunResult>> Run(CancellationToken ct)
    {
        await search.GetSettingsAsync(CurrentUserId, ct);
        return Ok(await search.RunAsync(DateTime.UtcNow, force: true, ct, CurrentUserId));
    }

    // ── The user's job-alert mailbox ─────────────────────────

    [HttpGet("mailbox")]
    public async Task<ActionResult<JobMailboxDto>> GetMailbox() =>
        Ok(ToDto(await db.JobMailboxes.AsNoTracking().FirstOrDefaultAsync(b => b.UserId == CurrentUserId)));

    /// <summary>Connects or changes the mailbox. The app password is stored encrypted and never shown again.</summary>
    [HttpPut("mailbox")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<JobMailboxDto>> SaveMailbox([FromBody] SaveJobMailboxRequest r)
    {
        if (!secrets.IsConfigured)
            return BadRequest(new { message = $"The server has no {SecretBox.KeyVariable} yet, so a mailbox cannot be connected." });
        var address = (r.Address ?? "").Trim();
        if (address.Length is < 6 or > 254 || !System.Net.Mail.MailAddress.TryCreate(address, out var parsed) || parsed.Address != address)
            return BadRequest(new { message = "Enter the mailbox address, e.g. name.jobs@gmail.com." });
        // Google shows the app password in groups of four: the spaces are not part of it
        var password = string.Concat((r.AppPassword ?? "").Where(c => !char.IsWhiteSpace(c)));
        if (password.Length > 200) return BadRequest(new { message = "That app password is too long." });

        var box = await db.JobMailboxes.FirstOrDefaultAsync(b => b.UserId == CurrentUserId);
        if (box is null)
        {
            if (password.Length == 0) return BadRequest(new { message = "Enter the app password of the mailbox." });
            box = new JobMailbox { UserId = CurrentUserId };
            db.JobMailboxes.Add(box);
        }
        if (!string.Equals(box.Address, address, StringComparison.OrdinalIgnoreCase))
        {
            if (password.Length == 0 && box.Address.Length > 0)
                return BadRequest(new { message = "A new address needs its app password." });
            // Another mailbox: start reading it from the beginning
            box.LastUid = null;
            box.UidValidity = null;
            box.LastResult = null;
            box.LastError = null;
            box.LastCheckedAt = null;
        }
        box.Address = address;
        if (password.Length > 0) box.PasswordCipher = secrets.Encrypt(password);
        box.Enabled = r.Enabled;
        box.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return Ok(ToDto(box));
    }

    /// <summary>Reads the mailbox now (with the user's search) and shows what happened.</summary>
    [HttpPost("mailbox/check")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<JobMailboxDto>> CheckMailbox(CancellationToken ct)
    {
        if (!await db.JobMailboxes.AnyAsync(b => b.UserId == CurrentUserId, ct)) return NotFound();
        await search.GetSettingsAsync(CurrentUserId, ct);
        await search.RunAsync(DateTime.UtcNow, force: true, ct, CurrentUserId);
        return Ok(ToDto(await db.JobMailboxes.AsNoTracking().FirstOrDefaultAsync(b => b.UserId == CurrentUserId, ct)));
    }

    /// <summary>Disconnects the mailbox: the address and the encrypted password are deleted.</summary>
    [HttpDelete("mailbox")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> DeleteMailbox()
    {
        var box = await db.JobMailboxes.FirstOrDefaultAsync(b => b.UserId == CurrentUserId);
        if (box is null) return NoContent();
        db.JobMailboxes.Remove(box);
        await db.SaveChangesAsync();
        return NoContent();
    }

    private IQueryable<JobLead> Mine() => db.JobLeads.Where(l => l.UserId == CurrentUserId);

    private JobMailboxDto ToDto(JobMailbox? b) => b is null
        ? new(false, null, false, false, secrets.IsConfigured, null, null, null)
        : new(true, b.Address, b.Enabled, b.PasswordCipher.Length > 0, secrets.IsConfigured, b.LastCheckedAt, b.LastResult, b.LastError);

    private static string Join(IReadOnlyList<string> items, int max)
    {
        var text = string.Join('\n', items);
        return text.Length <= max ? text : text[..max];
    }

    private static JobLeadDto ToDto(JobLead l) => new(
        l.Id, l.Source, l.Url, l.Title, l.Description, l.Skills,
        l.BudgetType, l.BudgetMin, l.BudgetMax, l.Currency, l.BudgetUsd, LeadSearchService.Budget(l),
        l.BidCount, l.AverageBid, l.PostedAt, l.FoundAt,
        l.Score, l.ScoreReasons, l.Status, l.NotifiedAt, l.ProjectId,
        l.FullText, ReadAnalysis(l.Analysis), l.AnalyzedAt, DescriptionIsFull(l), ReadLetter(l.Letter), l.LetterAt,
        l.ListingState, l.ListingChangedAt);

    /// <summary>
    /// True when the CRM has the listing's whole description: it came from the platform's API or a job board's feed
    /// and was not cut. Listings from emails have only the start of the text (the rest is on the page, which we do not read).
    /// </summary>
    private static bool DescriptionIsFull(JobLead l) =>
        !JobMailParser.IsMailSource(l.Source) && l.Description is { Length: > 0 and < LeadSearchService.MaxDescription };

    /// <summary>Russian text kept as it is, not as \u escapes (six times longer).</summary>
    private static readonly JsonSerializerOptions StoredJson =
        new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static ClientLetter? ReadLetter(string? json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try { return JsonSerializer.Deserialize<ClientLetter>(json); }
        catch (JsonException) { return null; }
    }

    private static JobAnalysis? ReadAnalysis(string? json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try { return JsonSerializer.Deserialize<JobAnalysis>(json); }
        catch (JsonException) { return null; }
    }

    private static FindWorkSettingsDto ToDto(LeadSearchSettings s) => new(
        s.Enabled, s.Skills, s.Keywords, s.StopWords, s.MinBudgetUsd, s.MinHourlyUsd, s.MaxBids, s.MaxAgeHours,
        s.NotifyTelegram, s.NotifyMinScore, s.LastRunAt, s.LastRunSummary, s.LastError);
}
