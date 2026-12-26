using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartCRM.API.Controllers;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.Tests;

/// <summary>The price list: the user edits and approves, assistants prepare drafts, and every change is in the history.</summary>
public class PriceListTests(CrmApp app) : IClassFixture<CrmApp>
{
    private record CreatedToken(string Token);

    private async Task<HttpClient> Key(HttpClient owner, string name, bool requests = true)
    {
        var made = await (await owner.PostJson("/api/tokens", new { name, rights = new { requests } })).Read<CreatedToken>();
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", made.Token);
        return client;
    }

    private static async Task<(string Text, bool IsError)> Call(HttpClient c, string tool, object arguments)
    {
        var message = JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name = tool, arguments } });
        var res = await c.PostAsync("/mcp", new StringContent(message, Encoding.UTF8, "application/json"));
        var result = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement.GetProperty("result");
        return (result.GetProperty("content")[0].GetProperty("text").GetString()!, result.GetProperty("isError").GetBoolean());
    }

    private static async Task<JsonElement> Ok(HttpClient c, string tool, object arguments)
    {
        var (text, failed) = await Call(c, tool, arguments);
        Assert.False(failed, text);
        return JsonDocument.Parse(text).RootElement;
    }

    private static async Task<string> Fails(HttpClient c, string tool, object arguments)
    {
        var (text, failed) = await Call(c, tool, arguments);
        Assert.True(failed, text);
        return text;
    }

    private static async Task<List<PriceChangeDto>> History(HttpClient c, string id) =>
        await (await c.GetAsync($"/api/service-offers/history?offerId={id}")).Read<List<PriceChangeDto>>();

    [Fact]
    public async Task Every_change_is_in_the_history_with_the_old_and_the_new_value()
    {
        var owner = await app.ClientFor(CrmApp.Manager);
        var name = $"Page {Guid.NewGuid():N}";
        var made = await (await owner.PostJson("/api/service-offers", new { name, category = " Websites ", priceFrom = 1900, priceTo = 2500, hoursFrom = 8.5 })).Read<ServiceOfferDto>();
        Assert.Equal(("Websites", 8.5m, false), (made.Category, made.HoursFrom, made.Approved));

        await (await owner.PutJson($"/api/service-offers/{made.Id}", new { name, category = "Websites", priceFrom = 1900.00m, priceTo = 2500, hoursFrom = 8.5, firstPrice = 990, approved = true })).Read<ServiceOfferDto>();
        // Saved again without a change: nothing to write down
        await (await owner.PutJson($"/api/service-offers/{made.Id}", new { name, category = "Websites", priceFrom = 1900, priceTo = 2500, hoursFrom = 8.5, firstPrice = 990, approved = true })).Read<ServiceOfferDto>();
        await (await owner.PutJson($"/api/service-offers/{made.Id}", new { name, category = "Websites", priceFrom = 1900, priceTo = 2500, hoursFrom = 8.5, firstPrice = 1200, approved = true })).Read<ServiceOfferDto>();
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/service-offers/{made.Id}")).StatusCode);

        var history = await History(owner, made.Id.ToString());
        Assert.Equal([("Deleted", null), ("FirstPrice", "1200"), ("Approved", "yes"), ("FirstPrice", "990"), ("Added", history[^1].NewValue)], history.Select(h => (h.Field, h.NewValue)));
        Assert.Equal("990", history[1].OldValue);
        Assert.Contains("1,900–2,500 ILS", history[^1].NewValue);
        Assert.Contains("first clients 1,200 ILS", history[0].OldValue);
        Assert.All(history, h => Assert.True(h.ByUser && h.Author.Length > 0 && h.OfferName == name));
    }

    [Fact]
    public async Task Wrong_prices_are_refused_and_only_managers_change_them()
    {
        var owner = await app.ClientFor(CrmApp.Manager);
        foreach (var bad in new object[]
                 {
                     new { name = " " }, new { name = "x", priceFrom = -1 }, new { name = "x", monthlyFrom = 5, monthlyTo = 4 }, new { name = "x", hoursFrom = 5, hoursTo = 4 },
                     new { name = "x", currency = "RUB" }, new { name = "x", extras = new string('a', 501) }, new { name = "x", approved = true }, new { name = "x", priceFrom = 1e12 },
                 })
            Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostJson("/api/service-offers", bad)).StatusCode);
        var viewer = await app.ClientFor(CrmApp.Viewer);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostJson("/api/service-offers", new { name = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.CreateClient().GetAsync("/api/service-offers/history")).StatusCode);
    }

    [Fact]
    public async Task Assistants_prepare_drafts_and_cannot_touch_an_approved_price()
    {
        var owner = await app.ClientFor(CrmApp.Manager);
        var gpt = await Key(owner, "ChatGPT");
        var reader = await Key(owner, "Reader", requests: false);
        var name = $"Post {Guid.NewGuid():N}";

        Assert.Contains("may not", await Fails(reader, "save_price_draft", new { name }));
        Assert.Contains("Give the name", await Fails(gpt, "save_price_draft", new { priceFrom = 5 }));
        Assert.Contains("lower", await Fails(gpt, "save_price_draft", new { name, priceFrom = 5, priceTo = 4 }));

        var draft = (await Ok(gpt, "save_price_draft", new { name, category = "Social media", priceFrom = 150, priceTo = 250, terms = "x" })).GetProperty("price");
        var id = draft.GetProperty("id").GetString()!;
        Assert.False(draft.GetProperty("approved").GetBoolean());
        Assert.False((await Ok(gpt, "save_price_draft", new { name = name.ToUpper(), priceFrom = 1 })).GetProperty("saved").GetBoolean());

        // Only what is given changes; null empties
        draft = (await Ok(gpt, "save_price_draft", new { id, priceTo = 300, terms = (string?)null })).GetProperty("price");
        Assert.Equal((150m, 300m, false), (draft.GetProperty("priceFrom").GetDecimal(), draft.GetProperty("priceTo").GetDecimal(), draft.TryGetProperty("terms", out _)));
        var history = await History(owner, id);
        Assert.Equal(["PriceTo", "Terms", "Added"], history.Select(h => h.Field));
        Assert.All(history, h => Assert.Equal(("ChatGPT", false), (h.Author, h.ByUser)));

        await (await owner.PutJson($"/api/service-offers/{id}", new { name, priceFrom = 200, approved = true })).Read<ServiceOfferDto>();
        Assert.Contains("approved by the user", await Fails(gpt, "save_price_draft", new { id, priceFrom = 1 }));
        var listed = (await Ok(reader, "list_prices", new { query = name, approved = true })).GetProperty("prices").EnumerateArray().Single();
        Assert.Equal(200m, listed.GetProperty("priceFrom").GetDecimal());
        Assert.Equal(0, (await Ok(reader, "list_prices", new { query = name, approved = false })).GetProperty("count").GetInt32());
    }

    [Fact]
    public void A_client_is_told_the_first_clients_price_and_never_a_draft()
    {
        var o = new ServiceOffer { Name = "Page", PriceFrom = 1900, PriceTo = 2500, FirstPrice = 990, MonthlyFrom = 149, Solves = "NoWebsite" };
        Assert.Equal("price not set", MeetingPrep.Price(o));
        o.Approved = true;
        Assert.Equal("990 ILS", MeetingPrep.Price(o));
        var p = new Prospect { Name = "Bakery", WebsiteState = WebsiteState.NotFound };
        var prep = MeetingPrep.Build(p, [], [o], "en", "Michael", DateTime.UtcNow).Offers;
        Assert.Contains("990 ILS (first clients, usually 1,900–2,500 ILS) + 149 ILS a month", prep);
        foreach (var catalogue in new[] { new[] { o }, [] })
        {
            var proposal = MeetingPrep.Proposal(p, new ProspectMeeting { StartsAt = DateTime.UtcNow, Offers = prep }, catalogue, "en", "Michael");
            Assert.Contains("990 ILS", proposal);
            Assert.DoesNotContain("1,900", proposal);
        }
        o.FirstPrice = null;
        Assert.Equal("1,900–2,500 ILS", MeetingPrep.Price(o));
    }

    [Fact]
    public async Task Prices_the_user_had_set_before_stay_approved()
    {
        var cs = new Npgsql.NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")) { Database = $"smartcrm_test_{Guid.NewGuid():N}" };
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(cs.ConnectionString).Options);
        try
        {
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync("Discussions");
            await db.Database.ExecuteSqlRawAsync("""UPDATE "ServiceOffers" SET "PriceFrom" = 1500 WHERE "Name" = 'One-page website'""");
            await migrator.MigrateAsync();
            var all = await db.ServiceOffers.AsNoTracking().ToListAsync();
            Assert.Equal((4, "One-page website", 1500m), (all.Count, all.Single(o => o.Approved).Name, all.Single(o => o.Approved).PriceFrom));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }
}
