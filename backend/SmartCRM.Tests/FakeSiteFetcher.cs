using System.Collections.Concurrent;
using SmartCRM.API.Services;

namespace SmartCRM.Tests;

/// <summary>Websites by host: the HTML to return, or null for a site that does not answer.</summary>
public sealed class FakeSiteFetcher : ISiteFetcher
{
    public ConcurrentDictionary<string, string?> Sites { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The HTML of a site that never answers (until the call gives up).</summary>
    public const string Hangs = "<hangs>";

    public async Task<FetchedPage> FetchAsync(Uri url, CancellationToken ct = default)
    {
        if (!Sites.TryGetValue(url.Host, out var html) || html is null) throw new HttpRequestException("No such host");
        if (html == Hangs) await Task.Delay(Timeout.Infinite, ct);
        return new FetchedPage(url, 200, html);
    }
}
