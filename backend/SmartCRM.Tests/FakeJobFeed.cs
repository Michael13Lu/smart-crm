using SmartCRM.API.Services;

namespace SmartCRM.Tests;

public sealed class FakeJobFeed : IJobFeed
{
    public string Source { get; set; } = "TestFeed";
    public TimeSpan Every { get; set; } = TimeSpan.Zero;
    public List<FeedProject> Projects { get; } = [];
    public bool Fail { get; set; }
    public int Fetches { get; private set; }

    public Task<IReadOnlyList<FeedProject>> FetchAsync(IReadOnlyList<string> skills, CancellationToken ct = default)
    {
        Fetches++;
        return Fail ? throw new HttpRequestException("feed is down") : Task.FromResult<IReadOnlyList<FeedProject>>(Projects.ToList());
    }

    public static FeedProject Listing(string id, string title, string[]? skills = null, decimal? max = 300, int bids = 3,
        double hoursAgo = 1, string description = "", string currency = "USD", decimal rate = 1m, string type = "fixed") =>
        new("TestFeed", id, title, description, $"https://example.com/projects/{id}", skills ?? ["C# Programming"],
            type, max is null ? null : max / 3, max, currency, rate, bids, null, DateTime.UtcNow.AddHours(-hoursAgo));
}
