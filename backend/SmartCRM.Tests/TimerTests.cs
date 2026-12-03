using System.Net;
using Microsoft.EntityFrameworkCore;

namespace SmartCRM.Tests;

public class TimerTests(CrmApp app) : IClassFixture<CrmApp>
{
    private async Task<ProjectView> NewOrder(HttpClient client, string status = "Agreed")
    {
        var res = await client.PostJson("/api/projects", new { title = $"Timer order {Guid.NewGuid():N}", currency = "USD", status });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return await res.Read<ProjectView>();
    }

    /// <summary>Pretends the user's timer was started some minutes ago.</summary>
    private Task Backdate(string email, int minutes) => app.WithDb(async db =>
    {
        var timer = await db.WorkTimers.SingleAsync(t => t.User.Email == email);
        timer.StartedAt = DateTime.UtcNow.AddMinutes(-minutes);
    });

    private async Task<ProjectView> Order(HttpClient client, Guid id) =>
        await (await client.GetAsync($"/api/projects/{id}")).Read<ProjectView>();

    [Fact]
    public async Task Stopping_logs_the_time_as_a_work_report_and_starts_the_work()
    {
        var client = await app.ClientFor(CrmApp.Manager);
        await CancelAny(client);
        var order = await NewOrder(client, status: "Agreed");

        var started = await (await client.PostAsync($"/api/projects/{order.Id}/timer/start", null)).Read<TimerView>();
        Assert.Equal(order.Id, started.ProjectId);
        Assert.Equal(order.Title, (await (await client.GetAsync("/api/projects/timer")).Read<TimerView>()).ProjectTitle);

        await Backdate(CrmApp.Manager, 90);
        var stop = await client.PostJson("/api/projects/timer/stop", new { summary = "Built the import screen" });
        var result = await stop.Read<TimerStopView>();
        Assert.True(result.Logged);
        Assert.Equal(1.5m, result.Hours);

        var after = await Order(client, order.Id);
        Assert.Equal(1.5m, after.Metrics!.LoggedHours);
        Assert.Contains(after.LogEntries!, e => e.Type == "WorkReport" && e.Summary == "Built the import screen" && e.Hours == 1.5m);
        Assert.Equal("InProgress", after.Status);
        Assert.Equal(HttpStatusCode.NoContent, (await client.GetAsync("/api/projects/timer")).StatusCode);
    }

    [Fact]
    public async Task Less_than_a_minute_is_not_logged()
    {
        var client = await app.ClientFor(CrmApp.Manager);
        await CancelAny(client);
        var order = await NewOrder(client, status: "InProgress");
        await client.PostAsync($"/api/projects/{order.Id}/timer/start", null);

        var result = await (await client.PostJson("/api/projects/timer/stop", new { })).Read<TimerStopView>();
        Assert.False(result.Logged);
        Assert.Equal(0, (await Order(client, order.Id)).Metrics!.LoggedHours);
    }

    [Fact]
    public async Task Starting_another_order_logs_the_running_one_first()
    {
        var client = await app.ClientFor(CrmApp.Manager);
        await CancelAny(client);
        var first = await NewOrder(client, status: "InProgress");
        var second = await NewOrder(client, status: "InProgress");

        await client.PostAsync($"/api/projects/{first.Id}/timer/start", null);
        await Backdate(CrmApp.Manager, 30);
        var now = await (await client.PostAsync($"/api/projects/{second.Id}/timer/start", null)).Read<TimerView>();

        Assert.Equal(second.Id, now.ProjectId);
        Assert.Equal(0.5m, (await Order(client, first.Id)).Metrics!.LoggedHours);
    }

    [Fact]
    public async Task Starting_the_same_order_again_keeps_the_original_start()
    {
        var client = await app.ClientFor(CrmApp.Manager);
        await CancelAny(client);
        var order = await NewOrder(client, status: "InProgress");
        var a = await (await client.PostAsync($"/api/projects/{order.Id}/timer/start", null)).Read<TimerView>();
        var b = await (await client.PostAsync($"/api/projects/{order.Id}/timer/start", null)).Read<TimerView>();
        Assert.Equal(a.StartedAt, b.StartedAt, TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public async Task Cancel_discards_the_time()
    {
        var client = await app.ClientFor(CrmApp.Manager);
        await CancelAny(client);
        var order = await NewOrder(client, status: "InProgress");
        await client.PostAsync($"/api/projects/{order.Id}/timer/start", null);
        await Backdate(CrmApp.Manager, 45);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("/api/projects/timer")).StatusCode);
        Assert.Equal(0, (await Order(client, order.Id)).Metrics!.LoggedHours);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostJson("/api/projects/timer/stop", new { })).StatusCode);
    }

    [Fact]
    public async Task Each_user_has_their_own_timer()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var admin = await app.ClientFor(CrmApp.Admin);
        await CancelAny(manager);
        await CancelAny(admin);
        var order = await NewOrder(manager, status: "InProgress");

        await manager.PostAsync($"/api/projects/{order.Id}/timer/start", null);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.GetAsync("/api/projects/timer")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await manager.GetAsync("/api/projects/timer")).StatusCode);
    }

    [Fact]
    public async Task Deleting_the_order_removes_its_timer()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var admin = await app.ClientFor(CrmApp.Admin);
        await CancelAny(manager);
        var order = await NewOrder(manager, status: "InProgress");
        await manager.PostAsync($"/api/projects/{order.Id}/timer/start", null);

        Assert.True((await admin.DeleteAsync($"/api/projects/{order.Id}")).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await manager.GetAsync("/api/projects/timer")).StatusCode);
    }

    [Fact]
    public async Task Viewers_cannot_use_the_timer()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var viewer = await app.ClientFor(CrmApp.Viewer);
        var order = await NewOrder(manager, status: "InProgress");
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsync($"/api/projects/{order.Id}/timer/start", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.GetAsync("/api/projects/timer")).StatusCode);
    }

    [Fact]
    public async Task Starting_a_timer_on_an_unknown_order_returns_404()
    {
        var client = await app.ClientFor(CrmApp.Manager);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/api/projects/{Guid.NewGuid()}/timer/start", null)).StatusCode);
    }

    private static async Task CancelAny(HttpClient client) => await client.DeleteAsync("/api/projects/timer");
}
