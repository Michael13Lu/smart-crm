using System.Net;
using SmartCRM.API.Services;

namespace SmartCRM.Tests;

/// <summary>Job boards in memory: an answer by the start of the address; a board without one is down.</summary>
public sealed class FakeVacancyBoards : IVacancyFetcher
{
    public Dictionary<string, string> Answers { get; } = [];
    public Dictionary<string, int> Pages { get; } = [];
    public List<string> Asked { get; } = [];

    public Task<string> GetAsync(string url, CancellationToken ct)
    {
        lock (Asked) Asked.Add(url);
        return Answers.Where(a => url.StartsWith(a.Key)).Select(a => a.Value).FirstOrDefault() is { } answer
            ? Task.FromResult(answer) : throw new HttpRequestException("down", null, HttpStatusCode.ServiceUnavailable);
    }

    public Task<int> StatusAsync(string url, CancellationToken ct) => Task.FromResult(Pages.GetValueOrDefault(url, 200));
}
