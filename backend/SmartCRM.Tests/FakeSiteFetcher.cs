using System.Collections.Concurrent;
using SmartCRM.API.Services;

namespace SmartCRM.Tests;

/// <summary>Websites by host: the HTML to return, or null for a site that does not answer.</summary>
public sealed class FakeSiteFetcher : ISiteFetcher
{
    public ConcurrentDictionary<string, string?> Sites { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Task<FetchedPage> FetchAsync(Uri url, CancellationToken ct = default) =>
        Sites.TryGetValue(url.Host, out var html) && html is not null
            ? Task.FromResult(new FetchedPage(url, 200, html))
            : throw new HttpRequestException("No such host");
}
