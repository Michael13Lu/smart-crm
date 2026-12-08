using System.Globalization;
using System.Text.Json;
using SmartCRM.Core.Entities;

namespace SmartCRM.API.Services;

/// <summary>
/// A listing as a platform returns it, before scoring.
/// <see cref="BidCount"/> is null where the platform does not show it (job boards).
/// <see cref="IsJobAd"/>: a contract or freelance opening posted by a company on a job board,
/// not a one-off project on a freelance marketplace; it is not marked down for reading like a job ad.
/// <see cref="WorkerRegions"/>: where the platform says the job is open (job boards); null when it does not say.
/// <see cref="SkillsFromText"/>: the listing has no skill tags (read from an email): search skills named in its text count.
/// <see cref="ProgrammingCategory"/>: the platform files it under programming (seen in its link), so it is kept
/// even when its short text names none of the search skills or keywords — with fewer points.
/// </summary>
public sealed record FeedProject(
    string Source,
    string ExternalId,
    string Title,
    string Description,
    string Url,
    IReadOnlyList<string> Skills,
    string BudgetType,
    decimal? BudgetMin,
    decimal? BudgetMax,
    string Currency,
    decimal? UsdRate,
    int? BidCount,
    decimal? AverageBid,
    DateTime PostedAt,
    bool IsJobAd = false,
    IReadOnlyList<string>? WorkerRegions = null,
    bool SkillsFromText = false,
    bool ProgrammingCategory = false)
{
    /// <summary>The upper budget (or the only one) in USD, when the platform gives a rate.</summary>
    public decimal? BudgetUsd => (BudgetMax ?? BudgetMin) is { } b && UsdRate is { } r ? Math.Round(b * r, 2) : null;
}

/// <summary>Where open listings come from. One implementation per platform; a fake in tests.</summary>
public interface IJobFeed
{
    string Source { get; }
    /// <summary>How often the platform may be asked; a search run in between skips it.</summary>
    TimeSpan Every => TimeSpan.Zero;
    Task<IReadOnlyList<FeedProject>> FetchAsync(IReadOnlyList<string> skills, CancellationToken ct = default);

    /// <summary>
    /// What the platform shows now for these listings, one state per id asked. Null: the platform cannot be asked
    /// about single listings (job boards, emails), or the answer could not be trusted.
    /// </summary>
    Task<IReadOnlyDictionary<string, ListingState>?> CheckAsync(IReadOnlyList<string> ids, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<string, ListingState>?>(null);
}

/// <summary>
/// Freelancer.com public API: open English-language projects in the given skills. No account or token needed —
/// it is the same data anyone sees on the site. Client details (deposit, rating) are not public there.
/// </summary>
public sealed class FreelancerFeed(HttpClient http, ILogger<FreelancerFeed> log) : IJobFeed
{
    private const string Api = "https://www.freelancer.com/api/projects/0.1";
    private static readonly Dictionary<string, int> SkillIds = new(StringComparer.OrdinalIgnoreCase);
    private static readonly SemaphoreSlim SkillLock = new(1, 1);

    public string Source => "Freelancer.com";

    public async Task<IReadOnlyList<FeedProject>> FetchAsync(IReadOnlyList<string> skills, CancellationToken ct = default)
    {
        var ids = await ResolveSkillsAsync(skills, ct);
        if (ids.Count == 0) return [];

        var query = string.Join('&', ids.Select(id => $"jobs[]={id}"))
                    + "&limit=100&languages[]=en&full_description=true&job_details=true&compact=true"; // bids are written in English
        using var doc = JsonDocument.Parse(await http.GetStringAsync($"{Api}/projects/active/?{query}", ct));
        if (!doc.RootElement.TryGetProperty("result", out var result) || !result.TryGetProperty("projects", out var projects))
            return [];

        var list = new List<FeedProject>();
        foreach (var p in projects.EnumerateArray())
        {
            try { list.Add(Parse(p)); }
            catch (Exception ex) { log.LogDebug("Skipped a Freelancer project: {Error}", ex.GetType().Name); }
        }
        return list;
    }

    /// <summary>
    /// Asks for the listings by id (up to 100 at a time). A listing the platform took down is simply missing
    /// from a successful answer ("Object doesn't exist" when asked alone); a closed one comes back with its status.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, ListingState>?> CheckAsync(IReadOnlyList<string> ids, CancellationToken ct = default)
    {
        var states = new Dictionary<string, ListingState>();
        foreach (var chunk in ids.Where(id => long.TryParse(id, out _)).Distinct().Chunk(100))
        {
            var query = string.Join('&', chunk.Select(id => $"projects[]={id}")) + "&compact=true&limit=100";
            using var doc = JsonDocument.Parse(await http.GetStringAsync($"{Api}/projects/?{query}", ct));
            // Anything but a clear success says nothing about the listings: none is marked removed
            if (Str(doc.RootElement, "status") != "success"
                || !doc.RootElement.TryGetProperty("result", out var result)
                || !result.TryGetProperty("projects", out var projects) || projects.ValueKind != JsonValueKind.Array)
                return null;

            var found = new Dictionary<string, ListingState>();
            foreach (var p in projects.EnumerateArray())
            {
                if (!p.TryGetProperty("id", out var idElement) || idElement.ValueKind != JsonValueKind.Number) continue;
                var deleted = p.TryGetProperty("deleted", out var d) && d.ValueKind == JsonValueKind.True;
                found[idElement.GetInt64().ToString(CultureInfo.InvariantCulture)] = deleted ? ListingState.Removed
                    : Str(p, "status") is "active" or null ? ListingState.Open : ListingState.Closed;
            }
            foreach (var id in chunk) states[id] = found.GetValueOrDefault(id, ListingState.Removed);
        }
        return states;
    }

    private FeedProject Parse(JsonElement p)
    {
        var currency = p.TryGetProperty("currency", out var c) ? c : default;
        var budget = p.TryGetProperty("budget", out var b) ? b : default;
        var bids = p.TryGetProperty("bid_stats", out var s) ? s : default;
        return new FeedProject(
            Source,
            p.GetProperty("id").GetInt64().ToString(CultureInfo.InvariantCulture),
            p.GetProperty("title").GetString() ?? "",
            Str(p, "description") ?? Str(p, "preview_description") ?? "",
            $"https://www.freelancer.com/projects/{Str(p, "seo_url")}",
            p.TryGetProperty("jobs", out var jobs) && jobs.ValueKind == JsonValueKind.Array
                ? jobs.EnumerateArray().Select(j => Str(j, "name")).OfType<string>().ToList()
                : [],
            Str(p, "type") ?? "fixed",
            Dec(budget, "minimum"),
            Dec(budget, "maximum"),
            Str(currency, "code") ?? "USD",
            Dec(currency, "exchange_rate"),
            bids.ValueKind == JsonValueKind.Object && bids.TryGetProperty("bid_count", out var n) && n.ValueKind == JsonValueKind.Number ? n.GetInt32() : 0,
            Dec(bids, "bid_avg"),
            DateTimeOffset.FromUnixTimeSeconds(p.GetProperty("time_submitted").GetInt64()).UtcDateTime);
    }

    /// <summary>Platform skill ids by name, cached for the life of the process.</summary>
    private async Task<List<int>> ResolveSkillsAsync(IReadOnlyList<string> names, CancellationToken ct)
    {
        await SkillLock.WaitAsync(ct);
        try
        {
            var missing = names.Where(n => !SkillIds.ContainsKey(n)).ToList();
            if (missing.Count > 0)
            {
                var query = string.Join('&', missing.Select(n => $"job_names[]={Uri.EscapeDataString(n)}"));
                using var doc = JsonDocument.Parse(await http.GetStringAsync($"{Api}/jobs/?{query}", ct));
                foreach (var j in doc.RootElement.GetProperty("result").EnumerateArray())
                    if (Str(j, "name") is { } name && j.TryGetProperty("id", out var id))
                        SkillIds[name] = id.GetInt32();
                foreach (var unknown in missing.Where(n => !SkillIds.ContainsKey(n)))
                    log.LogInformation("Freelancer.com has no skill named {Skill}", unknown);
            }
            return names.Where(SkillIds.ContainsKey).Select(n => SkillIds[n]).Distinct().ToList();
        }
        finally { SkillLock.Release(); }
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static decimal? Dec(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDecimal() : null;
}
