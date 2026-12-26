namespace SmartCRM.API.Services;

/// <summary>
/// Render's free service sleeps after 15 minutes without a request from outside and then needs about half a minute
/// to wake: an assistant gives up sooner and says that Smart CRM is not available. While the service runs, it opens
/// its own public address often enough to stay awake; after a stop .github/workflows/wake-api.yml wakes it.
/// </summary>
public class KeepAwakeWorker(HttpClient http, Uri health, TimeSpan every, ILogger<KeepAwakeWorker> logger) : BackgroundService
{
    public static readonly TimeSpan Every = TimeSpan.FromMinutes(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(every);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    using var answer = await http.GetAsync(health, stoppingToken);
                    if (!answer.IsSuccessStatusCode)
                        logger.LogWarning("Keep awake: {Url} answered {Status}", health, (int)answer.StatusCode);
                }
                // One failed request must not end the worker (nor, with it, the whole service)
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogWarning("Keep awake: {Url} did not answer ({Error})", health, ex.Message);
                }
            }
        }
        catch (OperationCanceledException) { }
    }
}
