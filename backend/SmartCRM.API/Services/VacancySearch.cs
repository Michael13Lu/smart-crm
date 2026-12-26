using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Services;

/// <summary>
/// Searches for vacancies with a profile: asks the sources, compares what they give with the profile, saves the best new
/// ones and tells the user. A source that fails is written in the report and does not stop the others.
/// </summary>
public sealed class VacancySearch(AppDbContext db, IVacancyFetcher fetcher, VacancyFeeds feeds, VacancyMail mail, WebVacancies web, VacancyReader reader, ITelegramClient telegram, ILogger<VacancySearch> log)
{
    public const string Author = "Automatic search";
    public static readonly TimeSpan KeepReports = TimeSpan.FromDays(90);
    private const int MaxInMessage = 5;
    private const int MaxOpenChecks = 15;
    /// <summary>With everything saved: a protection from a source that goes mad.</summary>
    private const int MaxSaved = 500;
    /// <summary>One search at a time: the server is small, and two would save the same vacancy twice.</summary>
    private static readonly SemaphoreSlim OneAtATime = new(1, 1);
    private static readonly string? AppUrl = Environment.GetEnvironmentVariable("FRONTEND_URL")?.TrimEnd('/');

    // ── The schedule ──────────────────────────────────────────────

    /// <summary>The nearest time of the schedule: the last one that came (<paramref name="back"/>) or the next one.</summary>
    private static DateTime? Slot(JobProfile p, DateTime nowUtc, bool back)
    {
        if (JobFit.Zone(p.Criteria.TimeZone) is not { } zone) return null;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(nowUtc, zone));
        var slots = Enumerable.Range(-8, 17).Select(today.AddDays).Where(d => p.Search.Days.Count == 0 || p.Search.Days.Contains(d.DayOfWeek))
            .SelectMany(d => p.Search.Times.Select(JobFit.Time).OfType<TimeOnly>().Select(t => JobFit.Utc(d, t, zone))).ToList();
        return back ? slots.Where(s => s <= nowUtc).Cast<DateTime?>().Max() : slots.Where(s => s > nowUtc).Cast<DateTime?>().Min();
    }

    /// <summary>A time missed while the server slept is made up for; a schedule just switched on starts at once.</summary>
    public static bool IsDue(JobProfile p, DateTime nowUtc) =>
        p.Enabled && p.Search.Auto && (p.LastSearchAt is null || Slot(p, nowUtc, back: true) > p.LastSearchAt);

    public static DateTime? NextAt(JobProfile p, DateTime nowUtc) => !p.Enabled || !p.Search.Auto ? null : IsDue(p, nowUtc) ? nowUtc : Slot(p, nowUtc, back: false);

    public async Task<int> RunDueAsync(DateTime nowUtc, CancellationToken ct)
    {
        var due = (await db.JobProfiles.AsNoTracking().Where(p => p.Enabled && p.User!.IsActive).ToListAsync(ct)).Where(p => IsDue(p, nowUtc)).ToList();
        foreach (var p in due)
            try { await RunAsync(p.Id, manual: false, nowUtc, ct); }
            catch (Exception e) when (e is not OperationCanceledException) { log.LogWarning(e, "Find job: the search of profile {ProfileId} failed", p.Id); }
            finally { db.ChangeTracker.Clear(); }
        await db.JobSearchRuns.Where(r => r.StartedAt < nowUtc - KeepReports).ExecuteDeleteAsync(ct);
        return due.Count;
    }

    // ── One search ────────────────────────────────────────────────

    /// <summary>The caller has checked whose profile it is.</summary>
    public async Task<JobSearchRun> RunAsync(Guid profileId, bool manual, DateTime nowUtc, CancellationToken ct)
    {
        JobProfile profile; JobSearchRun run; List<(Vacancy V, Fit Fit)> added;
        await OneAtATime.WaitAsync(ct);
        try
        {
            profile = await db.JobProfiles.Include(p => p.User).FirstAsync(p => p.Id == profileId, ct);
            // Written first: a search that breaks is not repeated every few minutes
            profile.LastSearchAt = nowUtc;
            await db.SaveChangesAsync(ct);

            var (found, sources) = await AskSourcesAsync(profile, nowUtc, ct);
            (added, var report) = await SaveAsync(profile, found, nowUtc, ct);
            await DeleteOldAsync(profile.UserId, nowUtc, ct);
            run = new JobSearchRun { UserId = profile.UserId, ProfileId = profile.Id, ProfileName = profile.Name, Manual = manual, StartedAt = nowUtc, Report = report with { Sources = sources } };
            db.JobSearchRuns.Add(run);
            await db.SaveChangesAsync(ct);
        }
        finally { OneAtATime.Release(); }
        // By hand the user waits for the answer: new ones are read by the queue in the next minutes
        if (manual || added.Count == 0) return run;

        // By the schedule nobody waits: read first, then tell only about what still fits
        var read = await reader.ReadFoundAsync(added.Select(a => a.V), ct);
        var still = added.Select(a => (a.V, Fit: JobFit.Evaluate(a.V.Facts, profile, nowUtc))).Where(a => a.Fit.Group != FitGroup.No).OrderBy(a => a.Fit.Group).ThenByDescending(a => a.Fit.Score ?? 0).ToList();
        var notified = still.Count > 0 && profile.Search.Notify && await NotifyAsync(profile, still, ct);
        run.Report = run.Report with { Read = read, ReadNotFitting = added.Count - still.Count, Notified = notified };
        await db.SaveChangesAsync(ct);
        return run;
    }

    private async Task<(List<FoundVacancy>, List<SourceReport>)> AskSourcesAsync(JobProfile p, DateTime nowUtc, CancellationToken ct)
    {
        bool Wanted(string name) => p.Search.Sources.Count == 0 || p.Search.Sources.Contains(name);
        var boards = VacancySources.All.Where(s => Wanted(s.Name)).ToList();
        var asked = boards.Select(s => feeds.SearchAsync(fetcher, s, p.Criteria, nowUtc, ct)).ToList();
        var found = new List<FoundVacancy>(); var reports = new List<SourceReport>();
        var searched = Wanted(VacancySources.Web) && (p.Search.Sources.Count > 0 || web.IsReady) ? web.SearchAsync(p, nowUtc, ct) : null;
        if (Wanted(VacancySources.Mail) && (p.Search.Sources.Count > 0 || await mail.IsConnected(p.UserId, ct)))
        {
            var letters = await mail.SearchAsync(p.UserId, nowUtc, ct);
            found.AddRange(letters.Found);
            reports.Add(new() { Source = VacancySources.Mail, Found = letters.Found.Count, Note = letters.Note, Error = letters.Error });
        }
        foreach (var (source, answer) in boards.Zip(await Task.WhenAll(asked)))
        {
            found.AddRange(answer.Found);
            reports.Add(new() { Source = source.Name, Found = answer.Found.Count, Error = answer.Error });
        }
        // Last: of a vacancy that came twice the first one is saved, and the others know more about it
        if (searched is not null)
        {
            var pages = await searched;
            found.AddRange(pages.Found);
            reports.Add(new() { Source = VacancySources.Web, Found = pages.Found.Count, Note = pages.Note, Error = pages.Error });
        }
        return (found, reports);
    }

    /// <returns>The best of what was saved, and the report about everything.</returns>
    private async Task<(List<(Vacancy V, Fit Fit)> Best, JobSearchReport Report)> SaveAsync(JobProfile p, List<FoundVacancy> found, DateTime nowUtc, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(nowUtc);
        // A title the board has cut short ("Customer service rep...") can stand for several vacancies of one company
        static string? Twin(string title, string? company) => company is null || title.EndsWith("...") || title.EndsWith('…') ? null : $"{title}\n{company}".ToLowerInvariant();
        var mine = await db.Vacancies.AsNoTracking().Where(v => v.UserId == p.UserId).Select(v => new { v.Id, v.UrlKey, v.Title, v.Company }).ToListAsync(ct);
        var byKey = new Dictionary<string, Guid>();
        foreach (var v in mine)
        {
            if (v.UrlKey is not null) byKey[v.UrlKey] = v.Id;
            if (Twin(v.Title, v.Company) is { } twin) byKey[twin] = v.Id;
        }

        var seen = new HashSet<Guid>(); var inThisSearch = new HashSet<string>();
        var fresh = new List<(VacancyFacts Facts, Fit Fit, bool Suits)>();
        int looked = 0, unfit = 0, old = 0;
        var keep = p.User!.VacancyKeepDays;
        foreach (var item in found)
        {
            var f = VacancyRules.Clean(VacancyRules.Shortened(VacancyRules.Clean(item.Facts)));
            f = f with { CheckedOn = today, FromMyCountry = VacancySources.TakesPeopleFrom(p.Criteria.Country, item) };
            if (VacancyRules.Check(f) is not null || VacancyRules.UrlKey(f.Url) is not { } key) continue;
            var twin = Twin(f.Title, f.Company);
            // The same vacancy on two boards, or in two emails
            if (inThisSearch.Contains(key) || (twin is not null && inThisSearch.Contains(twin))) continue;
            inThisSearch.Add(key);
            if (twin is not null) inThisSearch.Add(twin);
            looked++;
            if (byKey.TryGetValue(key, out var id) || (twin is not null && byKey.TryGetValue(twin, out id))) { seen.Add(id); continue; }
            // Otherwise one deleted for its age would come back with the next search
            if (keep > 0 && f.PostedOn < today.AddDays(-keep)) { old++; continue; }
            var fit = JobFit.Evaluate(f, p, nowUtc);
            var suits = fit.Group != FitGroup.No && (fit.Group != FitGroup.Clarify || p.Search.IncludeClarify) && IsRelevant(fit);
            if (!suits) unfit++;
            if (suits || p.Search.SaveAll) fresh.Add((f, fit, suits));
        }

        // Seen again on its board today: still open
        foreach (var v in await db.Vacancies.Where(v => seen.Contains(v.Id)).ToListAsync(ct))
            if (v.Facts.CheckedOn != today) v.Facts = v.Facts with { CheckedOn = today };

        var added = new List<(Vacancy, Fit)>(); var saved = 0;
        foreach (var (facts, fit, suits) in fresh.OrderByDescending(x => x.Suits).ThenBy(x => x.Fit.Group).ThenByDescending(x => x.Fit.Score ?? 0).ThenByDescending(x => x.Facts.PostedOn).Take(p.Search.SaveAll ? MaxSaved : p.Search.MaxNew))
        {
            // The free limits of the models would not be enough for everything: only the best are read and told about
            var best = suits && added.Count < p.Search.MaxNew;
            var v = new Vacancy { UserId = p.UserId, AddedBy = Author, ReadWanted = best && p.Search.Read && reader.IsReady && VacancyReader.HasText(facts) };
            VacancyRules.SetFacts(v, facts);
            db.Vacancies.Add(v);
            db.VacancyEvents.Add(VacancyRules.Note(v, VacancyEventKind.Added, $"{facts.Source}, profile “{p.Name}”", Author, byUser: false));
            saved++;
            if (best) added.Add((v, fit));
        }
        await db.SaveChangesAsync(ct);
        return (added, new JobSearchReport { Checked = looked, NotFitting = unfit, AlreadySaved = seen.Count, Added = saved, LeftOut = fresh.Count - saved, Old = old });
    }

    /// <summary>
    /// A profile that names professions or skills must meet one of them: with only "good to have" everything else on a board would come in as well.
    /// </summary>
    private static bool IsRelevant(Fit fit)
    {
        var named = fit.Checks.Where(c => c.Criterion is JobCriterion.Occupation or JobCriterion.Skills).ToList();
        return named.Count == 0 || named.Any(c => c.Answer == FitAnswer.Yes);
    }

    // ── Telegram ──────────────────────────────────────────────────

    private async Task<bool> NotifyAsync(JobProfile p, List<(Vacancy V, Fit Fit)> added, CancellationToken ct) =>
        telegram.IsConfigured && p.User is { IsActive: true, TelegramChatId: { } chat } && await telegram.SendMessageAsync(chat, Message(p.Name, added), ct);

    /// <summary>The user reads these reports in Russian.</summary>
    public static string Message(string profile, IReadOnlyList<(Vacancy V, Fit Fit)> added)
    {
        var sb = new StringBuilder($"💼 <b>Новые вакансии: {added.Count}</b>\nПрофиль: {E(profile, 100)}\n");
        foreach (var (v, fit) in added.Take(MaxInMessage))
        {
            var f = v.Facts;
            sb.Append("\n<b>").Append(E(f.Title, 150)).Append("</b>\n");
            sb.AppendJoin(" · ", new[] { E(f.Company, 80), Pay(f), E(f.Source, 60) }.Where(x => !string.IsNullOrEmpty(x))).Append('\n');
            var unknown = fit.Checks.Where(c => c.Level == CriterionLevel.Required && c.Answer == FitAnswer.Unknown).Select(c => Names.GetValueOrDefault(c.Criterion, c.Criterion.ToString())).ToList();
            sb.Append(fit.Group == FitGroup.Fits ? "✅ подходит" : "❓ уточнить");
            if (fit.Score is { } score) sb.Append($", совпадает {score}%");
            if (unknown.Count > 0) sb.Append(". Не указано: ").AppendJoin(", ", unknown);
            sb.Append("\n<a href=\"").Append(E(f.Url, 1000)).Append("\">Открыть вакансию</a>\n");
        }
        if (added.Count > MaxInMessage) sb.Append("\nИ ещё ").Append(added.Count - MaxInMessage).Append(" в Find job.\n");
        if (AppUrl is not null) sb.Append("\n<a href=\"").Append(E(AppUrl, 300)).Append("/find-job\">Все вакансии в Smart CRM</a>");
        return sb.ToString().TrimEnd();
    }

    private static readonly Dictionary<JobCriterion, string> Names = new()
    {
        [JobCriterion.Occupation] = "профессия", [JobCriterion.Industry] = "отрасль", [JobCriterion.Skills] = "навыки", [JobCriterion.Employment] = "занятость", [JobCriterion.Contract] = "вид договора",
        [JobCriterion.Format] = "формат", [JobCriterion.EmployerCountry] = "страна работодателя", [JobCriterion.FromMyCountry] = "берут ли из вашей страны", [JobCriterion.City] = "город",
        [JobCriterion.Schedule] = "часы работы", [JobCriterion.HoursPerWeek] = "часов в неделю", [JobCriterion.Salary] = "оплата", [JobCriterion.Languages] = "языки", [JobCriterion.Experience] = "опыт",
        [JobCriterion.Education] = "образование", [JobCriterion.OfficeTraining] = "обучение в офисе", [JobCriterion.PaidAccess] = "платежи", [JobCriterion.Age] = "дата",
    };

    private static string? Pay(VacancyFacts f)
    {
        static string N(decimal d) => d.ToString("#,0.##", CultureInfo.InvariantCulture);
        if ((f.SalaryFrom ?? f.SalaryTo) is null) return "оплата не указана";
        var sum = f.SalaryFrom is { } a && f.SalaryTo is { } b ? a == b ? N(a) : $"{N(a)}–{N(b)}" : f.SalaryFrom is { } from ? $"от {N(from)}" : $"до {N(f.SalaryTo!.Value)}";
        return $"{sum} {f.Currency}{f.SalaryPer switch { PayPeriod.Hour => " в час", PayPeriod.Month => " в месяц", PayPeriod.Year => " в год", _ => "" }}";
    }

    private static string E(string? s, int max) => WebUtility.HtmlEncode(s is null ? "" : s.Length <= max ? s : s[..(max - 1)] + "…");

    // ── What nobody needed ────────────────────────────────────────

    /// <summary>
    /// Deletes vacancies that came long ago and that neither the user nor his assistants did anything with. A status, a comment,
    /// a changed fact, a letter or an analysis keeps one for good.
    /// </summary>
    public async Task<int> DeleteOldAsync(string? userId, DateTime nowUtc, CancellationToken ct)
    {
        var deleted = 0;
        foreach (var u in await db.Users.Where(u => u.VacancyKeepDays > 0 && (userId == null || u.Id == userId)).Select(u => new { u.Id, u.VacancyKeepDays }).ToListAsync(ct))
        {
            var before = nowUtc.AddDays(-u.VacancyKeepDays);
            var old = await db.Vacancies.AsNoTracking().Where(v => v.UserId == u.Id && v.CreatedAt < before && v.Status == VacancyStatus.New).Where(VacancyRules.Untouched)
                .Select(v => new { v.Id, v.Application, v.Analysis }).ToListAsync(ct);
            var ids = old.Where(v => v.Analysis.At is null && v.Application == new VacancyApplication()).Select(v => v.Id).ToList();
            if (ids.Count > 0) deleted += await db.Vacancies.Where(v => ids.Contains(v.Id) && v.Status == VacancyStatus.New).ExecuteDeleteAsync(ct);
        }
        return deleted;
    }

    // ── Is it still open ──────────────────────────────────────────

    /// <summary>
    /// Opens the pages of saved vacancies that were not seen for some days, only on the boards that allow programs.
    /// "Not found" or "gone" closes the vacancy; any other answer says nothing.
    /// </summary>
    public async Task<int> CloseGoneAsync(DateTime nowUtc, CancellationToken ct)
    {
        var before = DateOnly.FromDateTime(nowUtc).AddDays(-2);
        var hosts = VacancySources.All.Select(s => s.Host + "/").ToList();
        VacancyStatus[] over = [VacancyStatus.Accepted, VacancyStatus.Refused, VacancyStatus.Skipped];
        // A part of them, chosen by chance: there can be thousands
        var candidates = (await db.Vacancies.AsNoTracking().Where(v => v.UrlKey != null && !over.Contains(v.Status) && v.User!.IsActive && hosts.Any(h => v.UrlKey.StartsWith(h)))
                .OrderBy(_ => EF.Functions.Random()).Take(MaxOpenChecks * 10).ToListAsync(ct))
            .Where(v => !v.Facts.Closed && (v.Facts.CheckedOn is not { } on || on <= before)).ToArray();
        var closed = 0;
        foreach (var one in candidates.Take(MaxOpenChecks))
        {
            int status;
            try { status = await fetcher.StatusAsync(one.Facts.Url!, ct); }
            catch (Exception) when (!ct.IsCancellationRequested) { continue; }
            if (status is not (404 or 410)) continue;
            if (await db.Vacancies.FirstOrDefaultAsync(v => v.Id == one.Id, ct) is not { } v) continue;
            v.Facts = v.Facts with { Closed = true };
            db.VacancyEvents.Add(VacancyRules.Note(v, VacancyEventKind.Changed, $"closed: the page is gone from {v.Facts.Source}", Author, byUser: false));
            await db.SaveChangesAsync(ct);
            closed++;
        }
        return closed;
    }
}

/// <summary>While the server is awake, looks every five minutes whose search is due, and once a day whether saved vacancies are still open.</summary>
public sealed class VacancySearchWorker(IServiceScopeFactory scopes, ILogger<VacancySearchWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(60), stoppingToken); // let startup and migrations finish
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));
        var opened = DateTime.MinValue;
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var search = scope.ServiceProvider.GetRequiredService<VacancySearch>();
                await search.RunDueAsync(DateTime.UtcNow, stoppingToken);
                if (DateTime.UtcNow - opened < TimeSpan.FromDays(1)) continue;
                opened = DateTime.UtcNow;
                await search.DeleteOldAsync(null, opened, stoppingToken);
                await search.CloseGoneAsync(opened, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "Find job: the automatic search failed"); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
