using System.Net;

namespace SmartCRM.Tests;

public class ProjectsTests(CrmApp app) : IClassFixture<CrmApp>
{
    private async Task<(HttpClient client, ProjectView project)> CreateOrder(string currency, decimal agreedPrice, string status = "InProgress")
    {
        var client = await app.ClientFor(CrmApp.Manager);
        var res = await client.PostJson("/api/projects", new
        {
            title = $"Order {Guid.NewGuid():N}",
            currency,
            agreedPrice,
            status,
        });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (client, await res.Read<ProjectView>());
    }

    [Fact]
    public async Task An_overdue_follow_up_stays_overdue_after_its_notification_is_read()
    {
        var client = await app.ClientFor(CrmApp.Manager);
        var res = await client.PostJson("/api/projects", new
        {
            title = $"Follow-up {Guid.NewGuid():N}",
            status = "BidSent",
            nextContactAt = DateTime.UtcNow.AddDays(-2),
        });
        var project = await res.Read<ProjectView>();

        var before = await (await client.GetAsync("/api/projects/agenda")).Read<AgendaView>();
        var item = Assert.Single(before.Overdue, i => i.ProjectId == project.Id);
        Assert.NotNull(item.ReminderId);

        // Reading the bell notification does not mean the client was contacted.
        Assert.True((await client.PostAsync($"/api/reminders/{item.ReminderId}/read", null)).IsSuccessStatusCode);

        var after = await (await client.GetAsync("/api/projects/agenda")).Read<AgendaView>();
        Assert.Contains(after.Overdue, i => i.ProjectId == project.Id);
    }

    [Fact]
    public async Task Viewer_can_read_orders_but_not_change_them()
    {
        var viewer = await app.ClientFor(CrmApp.Viewer);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync("/api/projects")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostJson("/api/projects", new { title = "Nope" })).StatusCode);
    }

    [Fact]
    public async Task Only_the_owner_can_delete_an_order()
    {
        var (manager, project) = await CreateOrder("USD", 100);
        var admin = await app.ClientFor(CrmApp.Admin);
        var viewer = await app.ClientFor(CrmApp.Viewer);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/projects/{project.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.DeleteAsync($"/api/projects/{project.Id}")).StatusCode);

        Assert.True((await manager.DeleteAsync($"/api/projects/{project.Id}")).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await manager.GetAsync($"/api/projects/{project.Id}")).StatusCode);
    }

    [Fact]
    public async Task Paying_the_full_price_of_a_delivered_order_marks_it_paid()
    {
        var (client, project) = await CreateOrder("USD", 500, status: "Delivered");

        var partial = await (await client.PostJson($"/api/projects/{project.Id}/payments", new { amount = 200 })).Read<ProjectView>();
        Assert.Equal("Delivered", partial.Status);
        Assert.Equal(200, partial.PaidAmount);
        Assert.Null(partial.PaidAt);

        var rest = await (await client.PostJson($"/api/projects/{project.Id}/payments", new { amount = 300 })).Read<ProjectView>();
        Assert.Equal("Paid", rest.Status);
        Assert.Equal(500, rest.PaidAmount);
        Assert.NotNull(rest.PaidAt);
    }

    [Theory]
    [InlineData("Paid")]
    [InlineData("Lost")]
    public async Task Closing_an_order_clears_its_next_action(string closedAs)
    {
        var client = await app.ClientFor(CrmApp.Manager);
        var project = await (await client.PostJson("/api/projects", new
        {
            title = $"Order {Guid.NewGuid():N}",
            status = "Delivered",
            agreedPrice = 300,
            nextAction = "Send the final build",
        })).Read<ProjectView>();
        Assert.Equal("Send the final build", project.NextAction);

        var closed = await (await client.PatchJson($"/api/projects/{project.Id}/status", new { status = closedAs })).Read<ProjectView>();
        Assert.Equal(closedAs, closed.Status);
        Assert.Null(closed.NextAction);
    }

    [Fact]
    public async Task A_payment_that_closes_the_order_shows_the_move_in_the_activity_feed()
    {
        var (client, project) = await CreateOrder("USD", 400, status: "Delivered");
        var paid = await (await client.PostJson($"/api/projects/{project.Id}/payments", new { amount = 400 })).Read<ProjectView>();
        Assert.Equal("Paid", paid.Status);

        var feed = await (await client.GetAsync("/api/activity?count=100")).Read<List<ActivityView>>();
        var mine = feed.Where(a => a.EntityId == project.Id).Select(a => a.Action).ToList();
        Assert.Contains("Recorded payment", mine);
        Assert.Contains("Moved project to Paid", mine);
    }

    [Fact]
    public async Task A_final_payment_closes_the_order_even_below_the_agreed_price()
    {
        var (client, project) = await CreateOrder("EUR", 1000, status: "Delivered");
        var paid = await (await client.PostJson($"/api/projects/{project.Id}/payments", new { amount = 900, isFinal = true })).Read<ProjectView>();
        Assert.Equal("Paid", paid.Status);
        Assert.Equal(900, paid.PaidAmount);
    }

    [Fact]
    public async Task A_prepayment_is_recorded_without_closing_the_order()
    {
        var (client, project) = await CreateOrder("USD", 800);
        var paid = await (await client.PostJson($"/api/projects/{project.Id}/payments", new { amount = 240, isPrepayment = true })).Read<ProjectView>();
        Assert.Equal("InProgress", paid.Status);
        Assert.Equal("Received", paid.PrepaymentStatus);
        Assert.Equal(240, paid.PaidAmount);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public async Task A_payment_must_be_positive(decimal amount)
    {
        var (client, project) = await CreateOrder("USD", 100);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostJson($"/api/projects/{project.Id}/payments", new { amount })).StatusCode);
    }

    [Fact]
    public async Task Insights_never_add_up_different_currencies()
    {
        var client = await app.ClientFor(CrmApp.Manager);
        var before = await (await client.GetAsync("/api/projects/insights")).Read<InsightsView>();
        decimal Received(InsightsView v, string cur) => v.Money.FirstOrDefault(m => m.Currency == cur)?.Received ?? 0;

        var (_, ils) = await CreateOrder("ILS", 1000);
        var (_, usd) = await CreateOrder("USD", 1000);
        await client.PostJson($"/api/projects/{ils.Id}/payments", new { amount = 180 });
        await client.PostJson($"/api/projects/{usd.Id}/payments", new { amount = 50 });

        var after = await (await client.GetAsync("/api/projects/insights")).Read<InsightsView>();
        Assert.Equal(180, Received(after, "ILS") - Received(before, "ILS"));
        Assert.Equal(50, Received(after, "USD") - Received(before, "USD"));
        Assert.Equal(after.Money.Count, after.Money.Select(m => m.Currency).Distinct().Count());
    }
}
