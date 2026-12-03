using System.Globalization;
using System.Net;

namespace SmartCRM.Tests;

/// <summary>Each test uses its own made-up currency code, so tests do not see each other's money.</summary>
public class ReportsTests(CrmApp app) : IClassFixture<CrmApp>
{
    private static readonly DateTime ThisMonth = new(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 12, 0, 0, DateTimeKind.Utc);
    private static string Key(DateTime d) => d.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    private static async Task<Guid> Order(HttpClient c, string currency, decimal price, string status = "InProgress", DateTime? expectedPaymentAt = null)
    {
        var res = await c.PostJson("/api/projects", new { title = $"Report {currency} {Guid.NewGuid():N}", currency, agreedPrice = price, status, expectedPaymentAt });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Read<ProjectView>()).Id;
    }

    private static Task Pay(HttpClient c, Guid id, decimal amount, DateTime date, bool isPrepayment = false, string? note = null) =>
        c.PostJson($"/api/projects/{id}/payments", new { amount, date, isPrepayment, note });

    private async Task<IncomeReportView> Report(HttpClient c, int months = 12) =>
        await (await c.GetAsync($"/api/reports/income?months={months}")).Read<IncomeReportView>();

    [Fact]
    public async Task Payments_land_in_their_month_and_currency()
    {
        var c = await app.ClientFor(CrmApp.Manager);
        var a = await Order(c, "AAA", 1000);
        var b = await Order(c, "BBB", 1000);
        await Pay(c, a, 300, ThisMonth.AddDays(2), isPrepayment: true);
        await Pay(c, a, 120.5m, ThisMonth.AddMonths(-1).AddDays(10));
        await Pay(c, b, 50, ThisMonth.AddDays(1));

        var r = await Report(c);
        MonthIncomeView Row(string cur, DateTime m) => r.Months.Single(x => x.Currency == cur && x.Month == Key(m));

        Assert.Equal(300, Row("AAA", ThisMonth).Received);
        Assert.Equal(120.5m, Row("AAA", ThisMonth.AddMonths(-1)).Received);
        Assert.Equal(50, Row("BBB", ThisMonth).Received);
        Assert.Equal(1, Row("BBB", ThisMonth).Payments);
        Assert.Equal(0, Row("BBB", ThisMonth.AddMonths(-1)).Received);
        Assert.Contains("AAA", r.Currencies);
        Assert.Contains("BBB", r.Currencies);
    }

    [Fact]
    public async Task Every_currency_has_a_row_for_every_month_of_the_window()
    {
        var c = await app.ClientFor(CrmApp.Manager);
        await Pay(c, await Order(c, "CCC", 100), 10, ThisMonth);

        var r = await Report(c, months: 6);
        Assert.Equal(Key(ThisMonth.AddMonths(-5)), r.FromMonth);
        Assert.Equal(Key(ThisMonth), r.ToMonth);
        Assert.Equal(6, r.Months.Count(m => m.Currency == "CCC"));
        Assert.Equal(r.Currencies.Count * 6, r.Months.Count);
    }

    [Fact]
    public async Task Payments_older_than_the_window_are_left_out()
    {
        var c = await app.ClientFor(CrmApp.Manager);
        var id = await Order(c, "DDD", 1000);
        await Pay(c, id, 70, ThisMonth.AddMonths(-3));
        await Pay(c, id, 5, ThisMonth);

        var r = await Report(c, months: 2);
        Assert.Equal(5, r.Months.Where(m => m.Currency == "DDD").Sum(m => m.Received));
        Assert.DoesNotContain(r.Payments, p => p.Currency == "DDD" && p.Amount == 70);
    }

    [Fact]
    public async Task Hours_and_paid_orders_are_counted_per_currency()
    {
        var c = await app.ClientFor(CrmApp.Manager);
        var id = await Order(c, "EEE", 400, status: "Delivered");
        await c.PostJson($"/api/projects/{id}/log", new { type = "WorkReport", summary = "Work", hours = 2.5m, date = ThisMonth.AddDays(1) });
        await Pay(c, id, 400, DateTime.UtcNow);

        var row = (await Report(c)).Months.Single(m => m.Currency == "EEE" && m.Month == Key(DateTime.UtcNow));
        Assert.Equal(2.5m, row.Hours);
        Assert.Equal(1, row.OrdersPaid);
        Assert.Equal(400, row.Received);
    }

    [Fact]
    public async Task Outstanding_shows_what_delivered_orders_still_owe()
    {
        var c = await app.ClientFor(CrmApp.Manager);
        var late = await Order(c, "FFF", 500, status: "Delivered", expectedPaymentAt: DateTime.UtcNow.AddDays(-3));
        await Pay(c, late, 200, DateTime.UtcNow);
        await Order(c, "FFF", 300, status: "Delivered", expectedPaymentAt: DateTime.UtcNow.AddDays(10));

        var o = (await Report(c)).Outstanding.Single(x => x.Currency == "FFF");
        Assert.Equal(600, o.AwaitingPayment);
        Assert.Equal(2, o.AwaitingOrders);
        Assert.Equal(300, o.Overdue);
        Assert.Equal(1, o.OverdueOrders);
    }

    [Fact]
    public async Task The_payment_list_carries_the_amount_order_and_note()
    {
        var c = await app.ClientFor(CrmApp.Manager);
        var id = await Order(c, "GGG", 1000);
        await Pay(c, id, 1234.5m, ThisMonth, note: "Invoice 7");

        var row = (await Report(c)).Payments.Single(p => p.Currency == "GGG");
        Assert.Equal(1234.5m, row.Amount);
        Assert.Equal(id, row.ProjectId);
        Assert.Equal("Invoice 7", row.Note);
        Assert.Equal("Payment received: 1234.5 GGG", row.Summary);
    }

    [Fact]
    public async Task Viewers_can_read_the_report_and_anonymous_users_cannot()
    {
        var viewer = await app.ClientFor(CrmApp.Viewer);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync("/api/reports/income")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.CreateClient().GetAsync("/api/reports/income")).StatusCode);
    }
}
