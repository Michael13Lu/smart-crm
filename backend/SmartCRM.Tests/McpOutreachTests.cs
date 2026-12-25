using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using SmartCRM.API.Services;

namespace SmartCRM.Tests;

/// <summary>The MCP tools for the day's outreach: get_outreach_queue and save_outreach_draft, and the drafts in the card.</summary>
public class McpOutreachTests(CrmApp app) : IClassFixture<CrmApp>
{
    private record CreatedToken(string Token);
    private record DraftView(Guid Id, string Channel, string Language, string Text, string AuthorName, DateTime UpdatedAt);
    private record CardView(Guid Id, string Status, int ContactCount, DateTime? NextContactAt, int DraftCount);

    private static string Unique(string s) => $"{s} {Guid.NewGuid():N}"[..(s.Length + 9)];
    private static string Mobile() => "050" + Random.Shared.Next(1_000_000, 9_999_999);

    private async Task<HttpClient> Key(HttpClient owner, bool businesses, string name = "Muse")
    {
        var res = await owner.PostJson("/api/tokens", new { name, rights = new { notes = false, businesses, tasks = false } });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await res.Read<CreatedToken>()).Token);
        return client;
    }

    private static async Task<(JsonElement Json, string Text, bool IsError)> Call(HttpClient c, string tool, object? arguments = null)
    {
        var message = JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name = tool, arguments = arguments ?? new { } } });
        var res = await c.PostAsync("/mcp", new StringContent(message, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var result = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement.GetProperty("result").Clone();
        var text = result.GetProperty("content")[0].GetProperty("text").GetString()!;
        var isError = result.GetProperty("isError").GetBoolean();
        return (isError ? default : JsonDocument.Parse(text).RootElement.Clone(), text, isError);
    }

    private static List<JsonElement> Items(JsonElement e, string name) => e.GetProperty(name).EnumerateArray().ToList();
    private static Guid Id(JsonElement e) => Guid.Parse(e.GetProperty("id").GetString()!);

    private static async Task<Guid> Add(HttpClient muse, object business)
    {
        var (b, text, failed) = await Call(muse, "add_business", business);
        Assert.False(failed, text);
        return Id(b);
    }

    [Fact]
    public async Task The_queue_puts_due_follow_ups_first_then_new_businesses_by_score_and_leaves_out_the_rest()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var muse = await Key(manager, businesses: true);
        var group = Unique("Queue niche");
        await Call(muse, "add_group", new { name = group, offerRu = "Онлайн-запись для салонов" });

        var mobile = Mobile();
        var overdue = await Add(muse, new { name = Unique("Overdue"), group, phone = mobile, score = 30, nextContactAt = DateTime.UtcNow.AddDays(-2).ToString("o"), language = "ru" });
        var best = await Add(muse, new { name = Unique("Best new"), group, phone = "03-" + Random.Shared.Next(1_000_000, 9_999_999), score = 90 });
        var good = await Add(muse, new { name = Unique("Good new"), group, email = $"{Guid.NewGuid():N}@example.com", score = 50 });
        var later = await Add(muse, new { name = Unique("Later"), group, phone = Mobile(), score = 99, nextContactAt = DateTime.UtcNow.AddDays(5).ToString("o") });
        var refused = await Add(muse, new { name = Unique("Refused"), group, phone = Mobile(), score = 95, doNotContact = true });
        var won = await Add(muse, new { name = Unique("Won"), group, phone = Mobile(), score = 95, status = "Won" });
        var silent = await Add(muse, new { name = Unique("No channel"), group, score = 80 });

        var reader = await Key(manager, businesses: false);
        var (queue, text, failed) = await Call(reader, "get_outreach_queue", new { group });
        Assert.False(failed, text);
        Assert.Equal([overdue, best, good], Items(queue, "queue").Select(Id));
        Assert.Equal([silent], Items(queue, "noChannel").Select(Id));
        Assert.Contains("find a way to reach them", Items(queue, "noChannel")[0].GetProperty("reason").GetString());

        var first = Items(queue, "queue")[0];
        Assert.Equal("follow-up overdue", first.GetProperty("why").GetString());
        Assert.Equal($"https://wa.me/972{mobile[1..]}", first.GetProperty("whatsappLink").GetString());
        Assert.Equal("Онлайн-запись для салонов", first.GetProperty("groupOffer").GetString());
        Assert.False(string.IsNullOrWhiteSpace(first.GetProperty("templateMessage").GetString()));
        // A landline gets no WhatsApp link
        Assert.False(Items(queue, "queue")[1].TryGetProperty("whatsappLink", out _));
        Assert.Equal(JsonValueKind.Object, queue.GetProperty("sendingTime").ValueKind);

        // Every business still in the funnel: the later follow-up too, never the refused or won ones
        var (all, _, _) = await Call(reader, "get_outreach_queue", new { group, onlyDue = false });
        var ids = Items(all, "queue").Select(Id).ToList();
        Assert.Contains(later, ids);
        Assert.DoesNotContain(refused, ids);
        Assert.DoesNotContain(won, ids);
        Assert.Equal(overdue, ids[0]);

        await Call(muse, "save_outreach_draft", new { businessId = overdue.ToString(), text = "Здравствуйте!" });
        var (withDraft, _, _) = await Call(reader, "get_outreach_queue", new { group });
        var draft = Assert.Single(Items(Items(withDraft, "queue")[0], "drafts"));
        Assert.Equal("Здравствуйте!", draft.GetProperty("text").GetString());

        var (ru, _, _) = await Call(reader, "get_outreach_queue", new { group, language = "ru" });
        Assert.Equal([overdue], Items(ru, "queue").Select(Id));
        var (strong, _, _) = await Call(reader, "get_outreach_queue", new { group, minScore = 60 });
        Assert.Equal([best], Items(strong, "queue").Select(Id));
        Assert.Single(Items((await Call(reader, "get_outreach_queue", new { group, limit = 1 })).Json, "queue"));
    }

    [Fact]
    public async Task A_draft_is_saved_replaced_shown_in_the_card_and_changes_nothing_else()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var muse = await Key(manager, businesses: true);
        var id = await Add(muse, new { name = Unique("Draft salon"), phone = Mobile(), language = "ru" });
        var before = await (await manager.GetAsync($"/api/prospects/{id}")).Read<CardView>();

        var (saved, text, failed) = await Call(muse, "save_outreach_draft", new { businessId = id.ToString(), text = "Привет! Первый вариант." });
        Assert.False(failed, text);
        Assert.False(saved.GetProperty("replaced").GetBoolean());
        Assert.Equal("whatsapp", saved.GetProperty("channel").GetString());
        Assert.Equal("ru", saved.GetProperty("language").GetString());

        var (replaced, _, _) = await Call(muse, "save_outreach_draft", new { businessId = id.ToString(), text = "Привет! Второй вариант.", channel = "whatsapp" });
        Assert.True(replaced.GetProperty("replaced").GetBoolean());
        await Call(muse, "save_outreach_draft", new { businessId = id.ToString(), text = "Hello by e-mail", channel = "email", language = "en" });

        var drafts = await (await manager.GetAsync($"/api/prospects/{id}/drafts")).Read<List<DraftView>>();
        Assert.Equal(2, drafts.Count);
        var wa = Assert.Single(drafts, d => d.Channel == "whatsapp");
        Assert.Equal("Привет! Второй вариант.", wa.Text);
        Assert.Equal("Muse (AI assistant)", wa.AuthorName);
        Assert.Equal("en", drafts.Single(d => d.Channel == "email").Language);

        // Not a contact: the stage, the counter and the follow-up date stay
        var after = await (await manager.GetAsync($"/api/prospects/{id}")).Read<CardView>();
        Assert.Equal(2, after.DraftCount);
        Assert.Equal(before.Status, after.Status);
        Assert.Equal(before.ContactCount, after.ContactCount);
        Assert.Equal(before.NextContactAt, after.NextContactAt);

        // get_business carries the drafts (the queue's own check is below)
        var (business, _, _) = await Call(muse, "get_business", new { id = id.ToString() });
        Assert.Equal(2, business.GetProperty("drafts").GetArrayLength());

        // The user throws one away in the card
        Assert.Equal(HttpStatusCode.NoContent, (await manager.DeleteAsync($"/api/prospects/{id}/drafts/{wa.Id}")).StatusCode);
        Assert.Single(await (await manager.GetAsync($"/api/prospects/{id}/drafts")).Read<List<DraftView>>());
        var viewer = await app.ClientFor(CrmApp.Viewer);
        var left = (await (await manager.GetAsync($"/api/prospects/{id}/drafts")).Read<List<DraftView>>())[0];
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.DeleteAsync($"/api/prospects/{id}/drafts/{left.Id}")).StatusCode);

        var actions = await (await manager.GetAsync("/api/tokens/actions?limit=200")).Read<List<JsonElement>>();
        Assert.Equal(3, actions.Count(x => x.GetProperty("tool").GetString() == "save_outreach_draft" && x.GetProperty("objectId").GetString() == id.ToString()));
    }

    [Fact]
    public async Task Another_assistants_draft_is_kept_beside_and_the_same_text_for_many_is_pointed_out()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var muse = await Key(manager, businesses: true);
        var claude = await Key(manager, businesses: true, name: "Claude");
        var id = await Add(muse, new { name = Unique("Two drafts"), phone = Mobile() });
        var other = await Add(muse, new { name = Unique("Same text"), phone = Mobile() });
        var general = Unique("Hello, do you need a site?");

        await Call(claude, "save_outreach_draft", new { businessId = id.ToString(), text = "Your site link is broken" });
        var (first, text, failed) = await Call(muse, "save_outreach_draft", new { businessId = id.ToString(), text = general });
        Assert.False(failed, text);
        Assert.False(first.GetProperty("replaced").GetBoolean());
        Assert.Equal("Your site link is broken", Assert.Single(Items(first, "otherDrafts")).GetProperty("text").GetString());

        var drafts = await (await manager.GetAsync($"/api/prospects/{id}/drafts")).Read<List<DraftView>>();
        Assert.Equal(["Claude (AI assistant)", "Muse (AI assistant)"], drafts.Select(d => d.AuthorName).Order());

        var (second, _, _) = await Call(muse, "save_outreach_draft", new { businessId = other.ToString(), text = general });
        Assert.Contains("1 more business", second.GetProperty("note").GetString());
    }

    [Fact]
    public async Task No_drafts_for_businesses_that_refused_and_none_through_a_read_only_key()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var muse = await Key(manager, businesses: true);
        var refused = await Add(muse, new { name = Unique("Said no"), phone = Mobile(), doNotContact = true });
        var (_, text, failed) = await Call(muse, "save_outreach_draft", new { businessId = refused.ToString(), text = "Hi" });
        Assert.True(failed);
        Assert.Contains("asked not to be contacted", text);

        var open = await Add(muse, new { name = Unique("Open"), phone = Mobile() });
        var (_, tooLong, tooLongFailed) = await Call(muse, "save_outreach_draft", new { businessId = open.ToString(), text = new string('x', 2001) });
        Assert.True(tooLongFailed);
        Assert.Contains("2000", tooLong);
        var (_, badChannel, badChannelFailed) = await Call(muse, "save_outreach_draft", new { businessId = open.ToString(), text = "Hi", channel = "fax" });
        Assert.True(badChannelFailed);
        Assert.Contains("channel must be one of", badChannel);

        var reader = await Key(manager, businesses: false);
        var (_, refusedKey, refusedKeyFailed) = await Call(reader, "save_outreach_draft", new { businessId = open.ToString(), text = "Hi" });
        Assert.True(refusedKeyFailed);
        Assert.Contains("may not add or change businesses", refusedKey);
        Assert.Empty(await (await manager.GetAsync($"/api/prospects/{open}/drafts")).Read<List<DraftView>>());
    }

    [Theory]
    [InlineData("050-123-4567", null, "972501234567")]
    [InlineData("+972 52 765 4321", "", "972527654321")]
    [InlineData("03-6123456", null, null)]
    [InlineData("077-1234567", "Israel", null)]
    [InlineData("+44 7700 900123", "United Kingdom", "447700900123")]
    [InlineData("7700 900123", "United Kingdom", null)]
    [InlineData(null, null, null)]
    public void WhatsApp_links_go_to_mobile_numbers_only(string? phone, string? country, string? expected) =>
        Assert.Equal(expected, OutreachRules.WhatsAppNumber(phone, country));
}
