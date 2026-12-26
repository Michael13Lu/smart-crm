using Microsoft.EntityFrameworkCore;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Services;

/// <summary>
/// Reads the text of a vacancy with the language model chosen in Settings (free ones, Groq or Gemini): a translation and the
/// facts the board did not mark. By the button, and by itself for vacancies the automatic search has just found.
/// Only the public text of the vacancy is sent, nothing about the user.
/// </summary>
public sealed class VacancyReader(AppDbContext db, JobAnalyzers analyzers, LeadSearchService settings, ILogger<VacancyReader> log)
{
    /// <summary>A shorter text has nothing to read: the title of an alert email and a city.</summary>
    public const int MinText = 60;
    private const int MaxTries = 3;
    /// <summary>The free limits are counted by the minute: how long to wait, and how many times, before the search reports.</summary>
    public static TimeSpan Wait { get; set; } = TimeSpan.FromSeconds(45);
    private const int MaxWaits = 4;
    /// <summary>The limit of the day may be over as well: then the queue rests.</summary>
    private static readonly TimeSpan Rest = TimeSpan.FromMinutes(15);
    private static DateTime _restUntil;
    /// <summary>One in the background at a time, so the search and the queue never read the same vacancy twice.</summary>
    private static readonly SemaphoreSlim OneAtATime = new(1, 1);

    public bool IsReady => analyzers.All.Any(a => a.IsConfigured);
    public static bool HasText(VacancyFacts f) => f.Description?.Length >= MinText && !f.Description.StartsWith(WebVacancies.Mark);

    /// <summary>Reads now and saves. A failure is thrown with words for the user.</summary>
    public async Task ReadAsync(Vacancy v, CancellationToken ct)
    {
        var s = await settings.GetSettingsAsync(v.UserId, ct);
        var (main, fallback) = await JobAnalysisModels.ForUserAsync(analyzers, s, ct);
        var country = await db.JobProfiles.Where(p => p.UserId == v.UserId).OrderBy(p => p.CreatedAt).Select(p => p.Criteria).FirstOrDefaultAsync(ct) is { Country.Length: > 0 } c ? c.Country : "Israel";
        var system = VacancyReadingPrompt.System(JobAnalysisLanguages.Names[JobAnalysisLanguages.Of(s.AnalysisLanguage)], country, DateOnly.FromDateTime(DateTime.UtcNow));
        var user = "The vacancy:\n" + VacancyReadingPrompt.Text(v.Facts);
        var (answer, by, _, _) = await JobAnalysisModels.AskAsync(async m =>
        {
            var text = await m.Analyzer.AskJsonAsync(system, user, m.Model, ct);
            return VacancyReadingPrompt.Merge(text, v.Facts, country) is null ? throw new JobAnalysisException("the model's answer could not be read, try again") : text;
        }, main, fallback, log, "Vacancy reading");

        // The user may have changed the vacancy meanwhile: his values stay
        await db.Entry(v).ReloadAsync(ct);
        if (db.Entry(v).State == EntityState.Detached) return;
        // What an earlier reading found is read anew; everything else is only filled in where blank
        var known = VacancyRules.Without(v.Facts, v.Reading.Quotes.Keys);
        var (facts, quotes, leftOut) = VacancyReadingPrompt.Merge(answer, known, country)!.Value;
        var changed = VacancyRules.Changed(v.Facts, facts);
        VacancyRules.SetFacts(v, facts);
        v.Reading = new VacancyReading { At = DateTime.UtcNow, By = by.ToString(), Quotes = quotes, LeftOut = leftOut };
        v.ReadWanted = false;
        if (changed.Count > 0) db.VacancyEvents.Add(VacancyRules.Note(v, VacancyEventKind.Changed, string.Join(", ", changed), $"AI, {by.Analyzer.Name}", byUser: false));
        await db.SaveChangesAsync(ct);
    }

    /// <summary>The strong and weak sides for this user, compared with the profile the vacancy suits best. Only by the button.</summary>
    public async Task AnalyzeAsync(Vacancy v, CancellationToken ct)
    {
        var s = await settings.GetSettingsAsync(v.UserId, ct);
        var (main, fallback) = await JobAnalysisModels.ForUserAsync(analyzers, s, ct);
        var profiles = await db.JobProfiles.AsNoTracking().Where(p => p.UserId == v.UserId && p.Enabled).OrderBy(p => p.CreatedAt).ToListAsync(ct);
        var fit = JobFit.Best(v.Facts, profiles, DateTime.UtcNow);
        var profile = profiles.FirstOrDefault(p => p.Id == fit?.ProfileId);
        var system = VacancyAnalysisPrompt.System(JobAnalysisLanguages.Names[JobAnalysisLanguages.Of(s.AnalysisLanguage)]);
        var user = VacancyAnalysisPrompt.User(v.Facts, profile, fit);
        var (answer, by, _, _) = await JobAnalysisModels.AskAsync(async m =>
            VacancyAnalysisPrompt.Parse(await m.Analyzer.AskJsonAsync(system, user, m.Model, ct), v.Facts, profile, fit) ?? throw new JobAnalysisException("the model's answer could not be read, try again"),
            main, fallback, log, "Vacancy analysis");
        v.Analysis = answer with { At = DateTime.UtcNow, By = by.ToString(), Profile = profile?.Name };
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Right after the automatic search, before its message. What the limits do not let through now stays in the queue.</summary>
    public async Task<int> ReadFoundAsync(IEnumerable<Vacancy> found, CancellationToken ct)
    {
        int read = 0, waits = 0;
        foreach (var v in found.Where(v => v.ReadWanted))
            while (true)
            {
                var (done, limit) = await TryAsync(v, ct);
                if (done) read++;
                if (!limit) break;
                if (++waits > MaxWaits) return read;
                await Task.Delay(Wait, ct);
            }
        return read;
    }

    /// <summary>The queue: a few vacancies that wait to be read.</summary>
    public async Task<int> ReadWaitingAsync(DateTime nowUtc, int count, CancellationToken ct)
    {
        if (!IsReady || nowUtc < _restUntil) return 0;
        var read = 0;
        foreach (var v in await db.Vacancies.Where(v => v.ReadWanted && v.User!.IsActive).OrderByDescending(v => v.CreatedAt).Take(count).ToListAsync(ct))
        {
            var (done, limit) = await TryAsync(v, ct);
            if (done) read++;
            if (!limit) continue;
            _restUntil = nowUtc + Rest;
            break;
        }
        return read;
    }

    private async Task<(bool Done, bool Limit)> TryAsync(Vacancy v, CancellationToken ct)
    {
        await OneAtATime.WaitAsync(ct);
        try
        {
            await db.Entry(v).ReloadAsync(ct);
            if (db.Entry(v).State == EntityState.Detached || !v.ReadWanted) return (false, false);
            await ReadAsync(v, ct);
            return (true, false);
        }
        catch (JobAnalysisException e) when (e.LimitReached) { return (false, true); }
        catch (JobAnalysisException e)
        {
            var tries = v.Reading.Tries + 1;
            v.Reading = v.Reading with { Tries = tries, Problem = e.Message };
            v.ReadWanted = tries < MaxTries;
            await db.SaveChangesAsync(ct);
            return (false, false);
        }
        finally { OneAtATime.Release(); }
    }
}

/// <summary>While the server is awake, reads a couple of waiting vacancies a minute: as many as the free limits allow.</summary>
public sealed class VacancyReadWorker(IServiceScopeFactory scopes, ILogger<VacancyReadWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<VacancyReader>().ReadWaitingAsync(DateTime.UtcNow, 2, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "Find job: reading of vacancies failed"); }
    }
}
