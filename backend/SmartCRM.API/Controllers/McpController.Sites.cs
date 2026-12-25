using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;

namespace SmartCRM.API.Controllers;

/// <summary>
/// The MCP tool check_website: the same website check as the "Check site" button (SiteAuditor, which refuses private
/// addresses), for one business or up to 20 at once. An empty Website field never becomes "has no site": looking for
/// a site stays with the user and the assistant.
/// </summary>
public partial class McpController
{
    public const int MaxSiteBatch = 20;
    /// <summary>A site checked this recently is skipped unless force is set.</summary>
    public const int FreshCheckDays = 30;
    private const int SiteParallel = 5;
    /// <summary>How long one site may take. Settable only so tests need not wait for real.</summary>
    public static TimeSpan SiteTimeout { get; set; } = TimeSpan.FromSeconds(15);
    /// <summary>The whole call stops here and answers with what it has: MCP clients do not wait forever.</summary>
    public static TimeSpan SiteBudget { get; set; } = TimeSpan.FromSeconds(40);

    private static IEnumerable<JsonObject> SiteTools() =>
    [
        Tool("check_website", "Check websites",
            $"Opens the businesses' websites like a visitor and writes into their cards what it found: does it open, HTTPS, made for phones, " +
            $"online booking, a contact form, a WhatsApp button, the copyright year. One business or up to {MaxSiteBatch}. " +
            $"Sites checked in the last {FreshCheckDays} days are skipped (skippedFresh) unless force is true. A business with no website " +
            "in its card comes back as noWebsiteListed: that does not mean it has none. The stored score is not changed; suggestedScore " +
            "shows what the check suggests. Sites that did not fit in the time come back as notChecked: call again for them. " +
            "Needs a key that may add and change businesses.",
            readOnly: false,
            ("businessId", Text("One business."), false),
            ("businessIds", new JsonObject
            {
                ["type"] = "array", ["maxItems"] = MaxSiteBatch, ["items"] = new JsonObject { ["type"] = "string" },
                ["description"] = $"Several businesses, up to {MaxSiteBatch}.",
            }, false),
            ("force", Bool($"Check again even if checked in the last {FreshCheckDays} days (default false)."), false)),
    ];

    private async Task<object> CheckWebsite(Caller c, JsonObject a, CancellationToken ct)
    {
        Require(c.Businesses, "add or change businesses");
        RequireEditor(c, "check businesses' websites");
        var ids = new List<Guid>();
        if (GuidArg(a, "businessId") is { } one) ids.Add(one);
        if (a["businessIds"] is JsonArray many)
            foreach (var item in many)
                ids.Add(item is JsonValue v && v.TryGetValue<string>(out var text) && Guid.TryParse(text, out var g)
                    ? g : throw new ToolProblem("businessIds must be business ids."));
        ids = ids.Distinct().ToList();
        if (ids.Count == 0) throw new ToolProblem("Give businessId or businessIds.");
        if (ids.Count > MaxSiteBatch) throw new ToolProblem($"Up to {MaxSiteBatch} businesses in one call.");
        var force = BoolArg(a, "force") ?? false;

        var now = DateTime.UtcNow;
        var found = await db.Prospects.Include(p => p.Group).Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var results = new Dictionary<Guid, (string Kind, object Body)>();
        var toCheck = new List<Prospect>();
        foreach (var id in ids)
        {
            if (!found.TryGetValue(id, out var p)) results[id] = ("notFound", new { id, result = "notFound", note = "No business with that id." });
            else if (string.IsNullOrWhiteSpace(p.Website))
                results[id] = ("noWebsiteListed", new
                {
                    id, name = p.Name, result = "noWebsiteListed", websiteState = p.WebsiteState.ToString(),
                    note = p.WebsiteState == WebsiteState.NotFound
                        ? "Someone looked for a site and found none" + (p.WebsiteSearchNote is { } where ? $" ({where})." : ".")
                        : "No website in the card yet. That does not mean it has none: look for it, then add it with update_business.",
                });
            else if (!force && p.AuditedAt > now.AddDays(-FreshCheckDays))
                results[id] = ("skippedFresh", new { id, name = p.Name, result = "skippedFresh", website = p.Website, checkedAt = p.AuditedAt, findings = Findings(p, now) });
            else toCheck.Add(p);
        }
        if (toCheck.Count > 0) await CheckDailyLimit(c, toCheck.Count, ct);

        // Fetch in parallel (no database here), then write the results one by one
        var auditor = HttpContext.RequestServices.GetRequiredService<SiteAuditor>();
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(SiteBudget);
        using var gate = new SemaphoreSlim(SiteParallel);
        var fetched = await Task.WhenAll(toCheck.Select(async p =>
        {
            try { await gate.WaitAsync(budget.Token); }
            catch (OperationCanceledException) { return (p, (SiteAuditResult?)null); }
            try
            {
                using var one = CancellationTokenSource.CreateLinkedTokenSource(budget.Token);
                one.CancelAfter(SiteTimeout);
                try { return (p, await auditor.AuditAsync(p.Website!, one.Token)); }
                catch (OperationCanceledException) when (!budget.IsCancellationRequested)
                {
                    return (p, new SiteAuditResult(false, null, null, null, null, null, null, null,
                        $"The site did not answer in {SiteTimeout.TotalSeconds:0} seconds"));
                }
                catch (OperationCanceledException) { return (p, (SiteAuditResult?)null); }
            }
            finally { gate.Release(); }
        }));
        ct.ThrowIfCancellationRequested();

        var points = await ProspectPoints.ForAsync(db, toCheck.Select(p => p.Id).ToList(), ct);
        foreach (var (p, audit) in fetched)
        {
            if (audit is null)
            {
                results[p.Id] = ("notChecked", new { id = p.Id, name = p.Name, result = "notChecked", website = p.Website, note = "Did not fit in this call's time: call again for it." });
                continue;
            }
            var before = Snapshot(p);
            var scoreBefore = ProspectScorer.Suggest(p, now, points.GetValueOrDefault(p.Id)).Score;
            ProspectsController.ApplyAudit(p, audit);
            p.UpdatedAt = now;
            var suggestion = ProspectScorer.Suggest(p, now, points.GetValueOrDefault(p.Id));
            var changes = Changes(before, Snapshot(p));
            Audit(c, "check_website", "business", p.Id, p.Name,
                audit.Reachable ? "checked the website" : $"checked the website: {audit.Error ?? "it does not open"}");
            results[p.Id] = ("checked", new
            {
                id = p.Id, name = p.Name, result = "checked", website = p.Website, checkedAt = p.AuditedAt, reachable = audit.Reachable,
                error = audit.Error, findings = Findings(p, now), changes,
                score = p.Score, suggestedScore = suggestion.Score, suggestedScoreBefore = scoreBefore,
                status = p.Status.ToString(),
            });
        }
        await db.SaveChangesAsync(ct);

        var list = ids.Select(id => results[id]).ToList();
        int Count(string kind) => list.Count(x => x.Kind == kind);
        return new
        {
            count = list.Count, @checked = Count("checked"), skippedFresh = Count("skippedFresh"),
            noWebsiteListed = Count("noWebsiteListed"), notChecked = Count("notChecked"), notFound = Count("notFound"),
            results = list.Select(x => x.Body),
        };
    }

    /// <summary>What the check found, in words: the need part of the score's reasons.</summary>
    private static IEnumerable<string> Findings(Prospect p, DateTime now) => ProspectScorer.Suggest(p, now).Need.Reasons;

    private static Dictionary<string, string> Snapshot(Prospect p) => new()
    {
        ["opens"] = YesNo(p.SiteReachable), ["HTTPS"] = YesNo(p.Https), ["made for phones"] = YesNo(p.MobileFriendly),
        ["online booking"] = YesNo(p.HasBooking), ["contact form"] = YesNo(p.HasContactForm), ["WhatsApp button"] = YesNo(p.HasWhatsApp),
        ["copyright year"] = p.CopyrightYear?.ToString() ?? "unknown", ["stage"] = p.Status.ToString(),
    };

    private static string YesNo(bool? b) => b switch { true => "yes", false => "no", null => "unknown" };

    private static List<string> Changes(Dictionary<string, string> before, Dictionary<string, string> after) =>
        after.Where(kv => before[kv.Key] != kv.Value).Select(kv => $"{kv.Key}: {before[kv.Key]} → {kv.Value}").ToList();
}
