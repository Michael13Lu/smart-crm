using System.Net;
using SmartCRM.API.Controllers;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;

namespace SmartCRM.Tests;

/// <summary>Website state, duplicates that must not be merged silently, "not scored" and large imports.</summary>
public class ProspectDuplicatesTests(CrmApp app) : IClassFixture<CrmApp>
{
    private record Message(string Language, string Kind, string Text);
    private record ConflictBody(string Message, Guid Id, bool Possible);
    private record Check(int Index, ImportVerdict Verdict, string? Reason, Guid? ExistingId);
    private record ImportResult(int Created, int Audited, List<Skip> Skipped);
    private record Skip(string Name, string Reason, int Index);
    private record Stats(int Total, int Unscored);

    private static string Phone() => "05" + Random.Shared.Next(10_000_000, 99_999_999);
    private static string Unique(string name) => $"{name} {Guid.NewGuid():N}"[..(name.Length + 9)];

    private async Task<ProspectDto> Add(HttpClient client, object body)
    {
        var res = await client.PostJson("/api/prospects", body);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return await res.Read<ProspectDto>();
    }

    [Fact]
    public async Task The_draft_says_no_site_only_when_someone_looked()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var notLooked = await Add(manager, new { name = Unique("Barber"), groupId = ProspectGroupDefaults.Beauty, phone = Phone() });
        var looked = await Add(manager, new { name = Unique("Barber"), groupId = ProspectGroupDefaults.Beauty, phone = Phone(), noWebsite = true });

        var draft = async (Guid id) =>
            (await (await manager.PostJson($"/api/prospects/{id}/message", new { language = "en" })).Read<Message>()).Text;
        Assert.DoesNotContain("couldn't find a website", await draft(notLooked.Id));
        Assert.Contains("couldn't find a website", await draft(looked.Id));
    }

    [Fact]
    public async Task The_website_state_follows_the_address()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var name = Unique("Clinic");
        var p = await Add(manager, new { name, phone = Phone(), noWebsite = true, noWebsiteSource = "Google search" });
        Assert.Equal("Google search", p.WebsiteSearchNote);

        var host = $"s{Guid.NewGuid():N}"[..12] + ".co.il";
        app.Sites.Sites[host] = "<html></html>";
        var listed = await (await manager.PutJson($"/api/prospects/{p.Id}", new { name, phone = p.Phone, website = host })).Read<ProspectDto>();
        Assert.Equal(WebsiteState.Listed, listed.WebsiteState);
        Assert.Null(listed.WebsiteSearchedAt);
        Assert.NotNull(listed.AuditedAt);

        // The address removed: unknown again, and the old site check no longer applies.
        var cleared = await (await manager.PutJson($"/api/prospects/{p.Id}", new { name, phone = p.Phone })).Read<ProspectDto>();
        Assert.Equal(WebsiteState.Unknown, cleared.WebsiteState);
        Assert.Null(cleared.AuditedAt);
        Assert.Empty(cleared.Findings);

        // Saving again without saying anything keeps "not found".
        var notFound = await (await manager.PutJson($"/api/prospects/{p.Id}", new { name, phone = p.Phone, noWebsite = true })).Read<ProspectDto>();
        var kept = await (await manager.PutJson($"/api/prospects/{p.Id}", new { name, phone = p.Phone, notes = "called" })).Read<ProspectDto>();
        Assert.Equal(WebsiteState.NotFound, kept.WebsiteState);
        Assert.Equal(notFound.WebsiteSearchedAt!.Value, kept.WebsiteSearchedAt!.Value, TimeSpan.FromMilliseconds(1)); // Postgres keeps microseconds
    }

    [Fact]
    public async Task Branches_sharing_a_phone_are_possible_duplicates_not_merged()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var phone = Phone();
        var chain = Unique("Max Dental");
        var first = await Add(manager, new { name = chain, phone, address = "Herzl St 10, Holon" });

        // Same name and phone, but another address: another branch, so the user decides.
        var branch = await manager.PostJson("/api/prospects", new { name = chain, phone, address = "Balfour 5, Bat Yam" });
        Assert.Equal(HttpStatusCode.Conflict, branch.StatusCode);
        var body = await branch.Read<ConflictBody>();
        Assert.True(body.Possible);
        Assert.Equal(first.Id, body.Id);
        Assert.Contains("another branch", body.Message);
        var second = await Add(manager, new { name = chain, phone, address = "Balfour 5, Bat Yam", allowDuplicate = true });

        // Once confirmed, editing either branch's notes does not raise the question again.
        var edited = await manager.PutJson($"/api/prospects/{first.Id}", new { name = chain, phone, address = "Herzl St 10, Holon", notes = "called" });
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        // But moving it to the other branch's address does.
        var moved = await manager.PutJson($"/api/prospects/{first.Id}", new { name = chain, phone, address = "Balfour 5, Bat Yam" });
        Assert.Equal(HttpStatusCode.Conflict, moved.StatusCode);
        Assert.Equal(second.Id, (await moved.Read<ConflictBody>()).Id);

        // Same phone and a similar name with no address to contradict it: the same business, never saved twice.
        var same = await manager.PostJson("/api/prospects", new { name = chain + " Ltd", phone = "+972 " + phone[1..], allowDuplicate = true });
        Assert.Equal(HttpStatusCode.Conflict, same.StatusCode);
        Assert.False((await same.Read<ConflictBody>()).Possible);
    }

    [Theory]
    [InlineData("מוסך גבע (Geva Auto Repair)", "Geva Auto Repair", true)]
    [InlineData("רואה חשבון כהן בע\"מ", "רואה חשבון כהן", true)]
    [InlineData("Ron Garage", "Ron Garage Jaffa", true)]
    [InlineData("Studio Hafif", "Barbershop Florentin", false)]
    [InlineData("Max", "Maxim Bakery", false)] // too short to count as part of another name
    public void Names_are_compared_without_brackets_and_legal_forms(string a, string b, bool similar)
    {
        var x = ProspectMatcher.Key(Guid.NewGuid(), a, null, null, "Herzl 1", null);
        var y = ProspectMatcher.Key(Guid.NewGuid(), b, null, null, "herzl st 1", null);
        Assert.Equal(similar ? DuplicateKind.Possible : DuplicateKind.None, ProspectMatcher.Compare(x, y).Kind);
    }

    [Fact]
    public async Task The_import_preview_tells_new_duplicate_possible_and_invalid_rows_apart()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var phone = Phone();
        var name = Unique("Garage Ofer");
        var existing = await Add(manager, new { name, phone, address = "Herzl 1" });
        var shared = Phone();
        var newName = Unique("New one");

        var res = await manager.PostJson("/api/prospects/import/check", new
        {
            items = new object[]
            {
                new { name = newName, phone = Phone() },
                new { name, phone },                                    // the business already in the list
                new { name = Unique("Other garage"), phone },           // same phone, different name
                new { name = "", phone = Phone() },                     // no name
                new { name = Unique("Twin"), phone = shared },
                new { name = Unique("Twin B"), phone = shared },        // same phone as the row above
            },
        });
        var checks = await res.Read<List<Check>>();
        Assert.Equal(
            [ImportVerdict.New, ImportVerdict.Duplicate, ImportVerdict.PossibleDuplicate, ImportVerdict.Invalid, ImportVerdict.New, ImportVerdict.PossibleDuplicate],
            checks.Select(c => c.Verdict));
        Assert.Equal(existing.Id, checks[1].ExistingId);
        Assert.Equal(existing.Id, checks[2].ExistingId);
        Assert.Null(checks[5].ExistingId);
        Assert.Contains("earlier in the file", checks[5].Reason);

        // The check saves nothing.
        Assert.Empty(await (await manager.GetAsync($"/api/prospects?q={Uri.EscapeDataString(newName)}")).Read<List<ProspectDto>>());
    }

    [Fact]
    public async Task Importing_the_same_list_again_adds_nothing_and_explains_each_row()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var items = Enumerable.Range(0, 5).Select(i => new { name = Unique($"Salon {i}"), phone = Phone(), score = 60 + i }).ToArray();
        var first = await (await manager.PostJson("/api/prospects/import", new { items })).Read<ImportResult>();
        Assert.Equal(5, first.Created);

        var again = await (await manager.PostJson("/api/prospects/import", new { items })).Read<ImportResult>();
        Assert.Equal(0, again.Created);
        Assert.Equal([0, 1, 2, 3, 4], again.Skipped.Select(s => s.Index));
        Assert.All(again.Skipped, s => Assert.StartsWith("Already in the list", s.Reason));
    }

    [Fact]
    public async Task A_possible_duplicate_is_imported_only_when_the_user_says_so()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var phone = Phone();
        await Add(manager, new { name = Unique("Call centre"), phone });
        var row = new { name = Unique("Branch"), phone, allowDuplicate = false };

        var skipped = await (await manager.PostJson("/api/prospects/import", new { items = new[] { row } })).Read<ImportResult>();
        Assert.Equal(0, skipped.Created);
        Assert.Contains("same phone", skipped.Skipped.Single().Reason);

        var confirmed = await (await manager.PostJson("/api/prospects/import", new { items = new[] { row with { allowDuplicate = true } } })).Read<ImportResult>();
        Assert.Equal(1, confirmed.Created);
    }

    [Fact]
    public async Task Two_imports_of_the_same_file_at_once_do_not_make_pairs()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var other = await app.ClientFor(CrmApp.Admin);
        var items = Enumerable.Range(0, 20).Select(i => new { name = Unique($"Dentist {i}"), phone = Phone() }).ToArray();

        var results = await Task.WhenAll(
            manager.PostJson("/api/prospects/import", new { items }),
            other.PostJson("/api/prospects/import", new { items }));
        var created = 0;
        foreach (var r in results) created += (await r.Read<ImportResult>()).Created;
        Assert.Equal(20, created);
    }

    [Fact]
    public async Task Businesses_without_a_score_have_their_own_filter()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var unscored = await Add(manager, new { name = Unique("No score"), phone = Phone() });
        var scored = await Add(manager, new { name = Unique("Scored"), phone = Phone(), score = 80 });

        var list = await (await manager.GetAsync("/api/prospects?unscored=true")).Read<List<ProspectDto>>();
        Assert.Contains(list, p => p.Id == unscored.Id);
        Assert.DoesNotContain(list, p => p.Id == scored.Id);
        Assert.All(list, p => Assert.Null(p.Score));

        var stats = await (await manager.GetAsync("/api/prospects/stats")).Read<Stats>();
        Assert.True(stats.Unscored >= 1);
        Assert.True(stats.Unscored < stats.Total);
    }
}
