using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using SmartCRM.API.Services;

namespace SmartCRM.Tests;

public class KeepAwakeTests
{
    /// <summary>The first request fails, the second gets an error page, the rest are fine.</summary>
    private sealed class Site : HttpMessageHandler
    {
        private int _asked;
        public readonly TaskCompletionSource<Uri?> Third = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var n = Interlocked.Increment(ref _asked);
            if (n == 1) throw new HttpRequestException("no connection");
            if (n == 3) Third.TrySetResult(request.RequestUri);
            return Task.FromResult(new HttpResponseMessage(n == 2 ? HttpStatusCode.BadGateway : HttpStatusCode.OK));
        }
    }

    [Fact]
    public async Task Keeps_asking_after_a_failure_and_stops_with_the_service()
    {
        var site = new Site();
        using var http = new HttpClient(site);
        using var worker = new KeepAwakeWorker(http, new Uri("https://crm.test/health"), TimeSpan.FromMilliseconds(20),
            NullLogger<KeepAwakeWorker>.Instance);

        await worker.StartAsync(CancellationToken.None);
        Assert.Equal("https://crm.test/health", (await site.Third.Task.WaitAsync(TimeSpan.FromSeconds(20)))?.ToString());

        await worker.StopAsync(CancellationToken.None);
        Assert.True(worker.ExecuteTask!.IsCompletedSuccessfully);
    }
}
