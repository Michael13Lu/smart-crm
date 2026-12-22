using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace SmartCRM.Tests;

/// <summary>
/// The MCP tools that fill the outreach funnel: adding businesses without duplicates, updating them,
/// writing down contacts, the new search filters, key rights and the log of what assistants changed.
/// </summary>
public class McpBusinessTests(CrmApp app) : IClassFixture<CrmApp>
{
    private record Rights(bool Notes, bool Businesses, bool Tasks, bool Orders = false);
    private record TokenInfo(Guid Id, string Name, Rights Rights);
    private record CreatedToken(TokenInfo Info, string Token);
    private record ActionDto(string KeyName, string Tool, string ObjectType, Guid? ObjectId, string ObjectName, string Summary);
    private record ContactDto(string Kind, string Outcome, string Text, string CreatedByName);
    private record ProspectDto(Guid Id, string Name, string? City, string? Phone, string Status, string? Problem, string? Offer,
        bool DoNotContact, DateTime? NextContactAt, DateTime? LastContactAt, string? Source);

    private static readonly Random Rng = new();
    /// <summary>A name, a city and a mobile number no other test uses (the businesses are shared by all users and tests).</summary>
    private static string Unique(string s) => $"{s} {Guid.NewGuid():N}"[..(s.Length + 9)];
    private static string Phone() => $"05{Rng.Next(2, 9)}-{Rng.Next(100, 999)}-{Rng.Next(1000, 9999)}";

    private async Task<(HttpClient Assistant, Guid KeyId)> Key(HttpClient owner, bool businesses, string name = "Muse")
    {
        var res = await owner.PostJson("/api/tokens", new { name, rights = new { notes = false, businesses, tasks = false } });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var made = await res.Read<CreatedToken>();
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", made.Token);
        return (client, made.Info.Id);
    }

    /// <summary>Calls a tool; returns its parsed JSON (or the error text) and whether it reported a problem.</summary>
    private static async Task<(JsonElement Json, string Text, bool IsError)> Call(HttpClient c, string tool, object arguments)
    {
        var message = JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name = tool, arguments } });
        var res = await c.PostAsync("/mcp", new StringContent(message, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var result = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement.GetProperty("result").Clone();
        var text = result.GetProperty("content")[0].GetProperty("text").GetString()!;
        var isError = result.GetProperty("isError").GetBoolean();
        return (isError ? default : JsonDocument.Parse(text).RootElement.Clone(), text, isError);
    }

    private static async Task<ProspectDto> Get(HttpClient c, Guid id) => await (await c.GetAsync($"/api/prospects/{id}")).Read<ProspectDto>();
    private static Guid Id(JsonElement e) => Guid.Parse(e.GetProperty("id").GetString()!);
    private async Task<int> CountNamed(string name)
    {
        var count = 0;
        await app.WithDb(db => { count = db.Prospects.Count(p => p.Name == name); return Task.CompletedTask; });
        return count;
    }

    [Fact]
    public async Task Add_business_creates_once_and_finds_duplicates_by_phone_site_name_and_city_and_idempotency_key()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var (muse, _) = await Key(manager, businesses: true);
        var name = Unique("Dental Smile");
        var city = Unique("Town");
        var phone = Phone();
        var site = $"{Guid.NewGuid():N}.co.il";

        var (created, _, failed) = await Call(muse, "add_business", new
        {
            name, city, phone, website = site, group = "clinics & DENTISTS", score = 72, source = "google_maps",
            problem = "No online booking, calls only", offer = "Booking with WhatsApp reminders", note = "Seen on Google Maps",
        });
        Assert.False(failed);
        Assert.False(created.GetProperty("alreadyExists").GetBoolean());
        Assert.Equal("Found", created.GetProperty("status").GetString());
        var id = Id(created);
        var card = await Get(manager, id);
        Assert.Equal("No online booking, calls only", card.Problem);
        Assert.Equal("Booking with WhatsApp reminders", card.Offer);
        Assert.Equal("google_maps", card.Source);

        // Same phone written another way, same name: the same business
        var intl = "+972 " + phone[1..].Replace("-", " ");
        var (samePhone, _, _) = await Call(muse, "add_business", new { name, phone = intl });
        Assert.True(samePhone.GetProperty("alreadyExists").GetBoolean());
        Assert.Equal(id, Id(samePhone));

        // Same site with www and https
        var (sameSite, _, _) = await Call(muse, "add_business", new { name, website = $"https://www.{site}/contact" });
        Assert.True(sameSite.GetProperty("alreadyExists").GetBoolean());

        // Same name in the same city, nothing else known
        var (sameCity, _, _) = await Call(muse, "add_business", new { name = name.ToUpperInvariant(), city });
        Assert.True(sameCity.GetProperty("alreadyExists").GetBoolean());
        Assert.Equal(id, Id(sameCity));

        // Only the phone matches: maybe a branch, so it is not added but pointed out
        var other = Unique("Other clinic");
        var (maybe, _, _) = await Call(muse, "add_business", new { name = other, phone });
        Assert.False(maybe.GetProperty("created").GetBoolean());
        Assert.Equal(id.ToString(), maybe.GetProperty("possibleDuplicate").GetProperty("id").GetString());
        var (confirmed, _, _) = await Call(muse, "add_business", new { name = other, phone, allowDuplicate = true });
        Assert.True(confirmed.GetProperty("created").GetBoolean());

        Assert.Equal(1, await CountNamed(name));

        // A repeated call with the same idempotency key gives the first answer and adds nothing
        var again = Unique("Repeat garage");
        var (first, _, _) = await Call(muse, "add_business", new { name = again, idempotencyKey = "k-" + again });
        var (second, _, _) = await Call(muse, "add_business", new { name = again, idempotencyKey = "k-" + again });
        Assert.Equal(Id(first), Id(second));
        Assert.Equal(1, await CountNamed(again));

        // Mistakes the assistant can fix
        var (_, badGroup, groupError) = await Call(muse, "add_business", new { name = Unique("X"), group = "Spaceships" });
        Assert.True(groupError);
        Assert.Contains("Clinics & dentists", badGroup);
        var (_, badScore, scoreError) = await Call(muse, "add_business", new { name = Unique("Y"), score = 150 });
        Assert.True(scoreError);
        Assert.Contains("0 and 100", badScore);
    }

    [Fact]
    public async Task Add_businesses_takes_a_list_skips_duplicates_inside_it_and_a_bad_item_does_not_stop_the_rest()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var (muse, _) = await Key(manager, businesses: true);
        var city = Unique("Batch city");
        var a = Unique("Alpha beauty");
        var b = Unique("Beta garage");
        object[] list =
        [
            new { name = a, city, phone = Phone() },
            new { name = a, city },                        // the same one again inside the list
            new { name = "", city },                       // invalid: no name
            new { name = b, city, status = "Researched" },
        ];

        var (result, _, failed) = await Call(muse, "add_businesses", new { businesses = list });
        Assert.False(failed);
        Assert.Equal(2, result.GetProperty("created").GetInt32());
        Assert.Equal(1, result.GetProperty("alreadyExisted").GetInt32());
        Assert.Equal(1, result.GetProperty("notAdded").GetInt32());
        var items = result.GetProperty("results").EnumerateArray().ToList();
        Assert.Equal(Id(items[0]), Id(items[1]));
        Assert.True(items[1].GetProperty("alreadyExists").GetBoolean());
        Assert.Contains("name", items[2].GetProperty("error").GetString());
        Assert.Equal("Researched", items[3].GetProperty("status").GetString());

        // The same list again adds nothing
        var (again, _, _) = await Call(muse, "add_businesses", new { businesses = list });
        Assert.Equal(0, again.GetProperty("created").GetInt32());
        Assert.Equal(3, again.GetProperty("alreadyExisted").GetInt32());
        Assert.Equal(1, await CountNamed(a));
        Assert.Equal(1, await CountNamed(b));

        var (_, tooMany, tooManyError) = await Call(muse, "add_businesses",
            new { businesses = Enumerable.Range(0, 51).Select(i => new { name = $"N{i}" }).ToArray() });
        Assert.True(tooManyError);
        Assert.Contains("50", tooMany);
    }

    [Fact]
    public async Task Update_business_changes_only_what_is_given_and_null_clears()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var (muse, _) = await Key(manager, businesses: true);
        var (made, _, _) = await Call(muse, "add_business", new { name = Unique("Lawyer office"), city = "Haifa", phone = Phone(), problem = "Old site" });
        var id = Id(made);
        var before = await Get(manager, id);

        var next = DateTime.UtcNow.AddDays(3).ToString("o");
        var (updated, _, failed) = await Call(muse, "update_business", new
        {
            id = id.ToString(), city = "Tel Aviv", problem = (string?)null, status = "Contacted", nextContactAt = next, offer = "Client intake form",
        });
        Assert.False(failed);
        Assert.Equal("Tel Aviv", updated.GetProperty("city").GetString());
        Assert.False(updated.TryGetProperty("problem", out _)); // cleared
        var after = await Get(manager, id);
        Assert.Equal(before.Phone, after.Phone);                // not given: untouched
        Assert.Equal("Contacted", after.Status);
        Assert.Equal("Client intake form", after.Offer);
        Assert.NotNull(after.NextContactAt);

        var (_, missing, missingError) = await Call(muse, "update_business", new { id = Guid.NewGuid().ToString(), city = "Eilat" });
        Assert.True(missingError);
        Assert.Contains("No business", missing);
        var (_, nothing, nothingError) = await Call(muse, "update_business", new { id = id.ToString() });
        Assert.True(nothingError);
        Assert.Contains("Nothing to change", nothing);

        // "Do not contact" can be set but never lifted by an assistant
        var (marked, _, _) = await Call(muse, "update_business", new { id = id.ToString(), doNotContact = true });
        Assert.True(marked.GetProperty("doNotContact").GetBoolean());
        Assert.Equal("Lost", marked.GetProperty("status").GetString());
        var (_, lift, liftError) = await Call(muse, "update_business", new { id = id.ToString(), doNotContact = false });
        Assert.True(liftError);
        Assert.Contains("Only the user", lift);
        Assert.True((await Get(manager, id)).DoNotContact);
    }

    [Fact]
    public async Task Record_contact_writes_the_log_and_moves_the_business()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var (muse, _) = await Key(manager, businesses: true, name: "Muse phone");
        var (made, _, _) = await Call(muse, "add_business", new { name = Unique("Hair studio"), phone = Phone() });
        var id = Id(made);

        // A message without an answer yet: contacted, follow-up planned automatically
        var (sent, _, failed) = await Call(muse, "record_contact", new
        {
            businessId = id.ToString(), channel = "whatsapp", summary = "Sent the first message about online booking", outcome = "no_reply",
        });
        Assert.False(failed);
        Assert.Equal("Contacted", sent.GetProperty("status").GetString());
        Assert.NotEqual(JsonValueKind.Null, sent.GetProperty("lastContactAt").ValueKind);
        Assert.True(DateTime.Parse(sent.GetProperty("nextContactAt").GetString()!).ToUniversalTime() > DateTime.UtcNow);

        // They answered and a meeting was set, with the next step given
        var when = new DateTime(2027, 1, 5, 8, 0, 0, DateTimeKind.Utc);
        var (met, _, _) = await Call(muse, "record_contact", new
        {
            businessId = id.ToString(), channel = "phone", direction = "in", summary = "Called back, wants to see a demo",
            outcome = "meeting_set", nextContactAt = when.ToString("o"),
        });
        Assert.Equal("Meeting", met.GetProperty("status").GetString());
        Assert.Equal(when, DateTime.Parse(met.GetProperty("nextContactAt").GetString()!).ToUniversalTime());

        var log = await (await manager.GetAsync($"/api/prospects/{id}/contacts")).Read<List<ContactDto>>();
        var call = Assert.Single(log, x => x.Kind == "Call");
        Assert.Equal("Interested", call.Outcome);
        Assert.Contains("they wrote first", call.Text);
        Assert.Equal("Muse phone (AI assistant)", call.CreatedByName);

        // A refusal marks "do not contact"; after it nothing more can be written down
        var (refused, _, _) = await Call(muse, "record_contact", new
        {
            businessId = id.ToString(), channel = "whatsapp", direction = "in", summary = "Asked us to stop writing", outcome = "asked_not_to_contact",
        });
        Assert.True(refused.GetProperty("doNotContact").GetBoolean());
        var (_, blocked, blockedError) = await Call(muse, "record_contact", new { businessId = id.ToString(), channel = "email", summary = "Follow-up" });
        Assert.True(blockedError);
        Assert.Contains("asked not to be contacted", blocked);

        var (_, badChannel, channelError) = await Call(muse, "record_contact", new { businessId = id.ToString(), channel = "pigeon", summary = "x" });
        Assert.True(channelError);
        Assert.Contains("whatsapp", badChannel);
    }

    [Fact]
    public async Task Search_businesses_filters_and_hides_do_not_contact_unless_asked()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var (muse, _) = await Key(manager, businesses: true);
        var city = Unique("Filter city");
        var soon = DateTime.UtcNow.AddHours(-1).ToString("o");
        var later = DateTime.UtcNow.AddDays(20).ToString("o");
        await Call(muse, "add_businesses", new
        {
            businesses = new object[]
            {
                new { name = Unique("High clinic"), city, group = "Clinics & dentists", score = 90, nextContactAt = soon },
                new { name = Unique("Low clinic"), city, group = "Clinics & dentists", score = 30, nextContactAt = later },
                new { name = Unique("Garage"), city, group = "Garages & workshops", score = 80 },
                new { name = Unique("Refused clinic"), city, group = "Clinics & dentists", score = 95, doNotContact = true },
            },
        });

        async Task<List<string>> Names(object args)
        {
            var (found, text, isError) = await Call(muse, "search_businesses", args);
            Assert.False(isError, text);
            return found.GetProperty("businesses").EnumerateArray().Select(b => b.GetProperty("name").GetString()!).ToList();
        }

        var clinics = await Names(new { city, group = "Clinics & dentists" });
        Assert.Equal(2, clinics.Count);                                 // the refused one is hidden
        Assert.DoesNotContain(clinics, n => n.StartsWith("Refused"));
        Assert.Equal(3, (await Names(new { city, group = "Clinics & dentists", includeDoNotContact = true })).Count);
        Assert.Equal(2, (await Names(new { city, minScore = 80 })).Count);
        var due = Assert.Single(await Names(new { city, dueBefore = DateTime.UtcNow.ToString("o") }));
        Assert.StartsWith("High clinic", due);
    }

    [Fact]
    public async Task A_reading_key_changes_nothing_and_every_change_is_logged_with_the_key()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var (reader, keyId) = await Key(manager, businesses: false, name: "Muse read");
        var (writer, _) = await Key(manager, businesses: true);
        var (made, _, _) = await Call(writer, "add_business", new { name = Unique("Accountant") });
        var id = Id(made).ToString();

        foreach (var (tool, args) in new (string, object)[]
                 {
                     ("add_business", new { name = Unique("Z") }),
                     ("add_businesses", new { businesses = new[] { new { name = Unique("Z") } } }),
                     ("update_business", new { id, city = "Ashdod" }),
                     ("record_contact", new { businessId = id, channel = "phone", summary = "Called" }),
                     ("add_note", new { text = "Hello" }),
                 })
        {
            var (_, text, isError) = await Call(reader, tool, args);
            Assert.True(isError, tool);
            Assert.Contains("may not", text);
        }
        var (_, readText, readError) = await Call(reader, "get_business", new { id });
        Assert.False(readError, readText);

        // The owner allows businesses: the same key may now write
        var allowed = await (await manager.PutJson($"/api/tokens/{keyId}/rights", new { notes = false, businesses = true, tasks = false })).Read<TokenInfo>();
        Assert.True(allowed.Rights.Businesses);
        Assert.False(allowed.Rights.Orders);
        var (_, _, nowFails) = await Call(reader, "update_business", new { id, city = "Ashdod" });
        Assert.False(nowFails);
        // Clients & orders is its own right
        var orders = await (await manager.PutJson($"/api/tokens/{keyId}/rights", new { notes = false, businesses = true, tasks = false, orders = true })).Read<TokenInfo>();
        Assert.True(orders.Rights.Orders);
        var keys = await (await manager.GetAsync("/api/tokens")).Read<List<TokenInfo>>();
        Assert.True(keys.Single(k => k.Id == keyId).Rights.Orders);

        var actions = await (await manager.GetAsync("/api/tokens/actions")).Read<List<ActionDto>>();
        Assert.Contains(actions, a => a.KeyName == "Muse read" && a.Tool == "update_business" && a.ObjectId == Guid.Parse(id) && a.Summary.Contains("city"));
        Assert.Contains(actions, a => a.KeyName == "Muse" && a.Tool == "add_business" && a.ObjectId == Guid.Parse(id));
        // Another user does not see them
        var viewer = await app.ClientFor(CrmApp.Viewer);
        Assert.DoesNotContain(id, await viewer.GetStringAsync("/api/tokens/actions"));
        // Another user cannot change this key
        Assert.Equal(HttpStatusCode.NotFound, (await viewer.PutJson($"/api/tokens/{keyId}/rights", new { notes = true, businesses = true, tasks = true })).StatusCode);
    }
}
