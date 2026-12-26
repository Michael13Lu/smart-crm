using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Services;

/// <summary>
/// All vacancies of a user, for the list and its filters. There can be thousands with long texts, so they stay in memory and
/// only the rows that changed are read again: the database keeps a version of every row by itself (xmin).
/// </summary>
public sealed class VacancyShelf(AppDbContext db, IMemoryCache cache)
{
    private sealed record Stamp(Guid Id, string Version);

    /// <summary>Shared between requests: only to read.</summary>
    public async Task<List<Vacancy>> AllAsync(string userId, CancellationToken ct)
    {
        var stamps = await db.Database.SqlQuery<Stamp>($"""SELECT "Id", xmin::text AS "Version" FROM "Vacancies" WHERE "UserId" = {userId}""").ToListAsync(ct);
        var key = $"vacancies:{userId}";
        var known = cache.Get<Dictionary<Guid, (string Version, Vacancy V)>>(key) ?? [];
        var changed = stamps.Where(s => !known.TryGetValue(s.Id, out var k) || k.Version != s.Version).Select(s => s.Id).ToList();
        var read = changed.Count == 0 ? [] : await db.Vacancies.AsNoTracking().Where(v => v.UserId == userId && changed.Contains(v.Id)).ToDictionaryAsync(v => v.Id, ct);
        var now = new Dictionary<Guid, (string, Vacancy)>(stamps.Count);
        foreach (var s in stamps)
            if (read.TryGetValue(s.Id, out var v)) now[s.Id] = (s.Version, v);
            else if (known.TryGetValue(s.Id, out var k) && k.Version == s.Version) now[s.Id] = k;
        cache.Set(key, now, new MemoryCacheEntryOptions { SlidingExpiration = TimeSpan.FromMinutes(20) });
        return now.Values.Select(x => x.Item2).ToList();
    }
}
