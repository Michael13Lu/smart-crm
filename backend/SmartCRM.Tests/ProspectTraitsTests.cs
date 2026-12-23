using System.Net;
using System.Text.Json;

namespace SmartCRM.Tests;

/// <summary>The user's characteristics of businesses: define them, mark what each business has, filter by them.</summary>
public class ProspectTraitsTests(CrmApp app) : IClassFixture<CrmApp>
{
    private record Trait(Guid Id, string Name, string Kind, List<string> Options, string Scope, Guid? GroupId, string? GroupName,
        Guid? ProspectId, string? ProspectName, int SortOrder, int Applies, int Checked);
    private record BusinessTrait(Guid TraitId, string Name, string Kind, List<string> Options, string Scope, string? GroupName,
        string? Value, DateTime? UpdatedAt, string? UpdatedBy);
    private record Business(Guid Id, string Name, Guid? GroupId, int TraitsChecked, int TraitsTotal);
    private record Group(Guid Id, string Name);

    private static string Unique(string s) => $"{s} {Guid.NewGuid():N}"[..(s.Length + 9)];

    private static async Task<string> Message(HttpResponseMessage res)
    {
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        return JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement.GetProperty("message").GetString()!;
    }

    private static async Task<Group> NewGroup(HttpClient c) =>
        await (await c.PostJson("/api/prospect-groups", new { name = Unique("Group"), isActive = true, needsBooking = false })).Read<Group>();

    private static async Task<Business> NewBusiness(HttpClient c, Guid? groupId = null) =>
        await (await c.PostJson("/api/prospects", new { name = Unique("Business"), groupId })).Read<Business>();

    private static async Task<Trait> NewTrait(HttpClient c, object body)
    {
        var res = await c.PostJson("/api/prospect-traits", body);
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        return await res.Read<Trait>();
    }

    private static async Task<List<BusinessTrait>> Set(HttpClient c, Guid business, Guid trait, string? value)
    {
        var res = await c.PutJson($"/api/prospects/{business}/traits/{trait}", new { value });
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        return await res.Read<List<BusinessTrait>>();
    }

    private static async Task<List<Guid>> Filtered(HttpClient c, Guid trait, string value) =>
        (await (await c.GetAsync($"/api/prospects?traitId={trait}&traitValue={Uri.EscapeDataString(value)}")).Read<List<Business>>()).Select(b => b.Id).ToList();

    [Fact]
    public async Task Characteristics_are_for_all_one_group_or_one_business_and_never_two_of_one_name()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var salons = await NewGroup(manager);
        var garages = await NewGroup(manager);
        var parkingName = Unique("Parking");
        var parking = await NewTrait(manager, new { name = parkingName, kind = "yes_no" });
        Assert.Equal("all", parking.Scope);
        var chairs = await NewTrait(manager, new { name = "Chairs", kind = "number", groupId = salons.Id });
        Assert.Equal("group", chairs.Scope);
        // Another group may have its own "Chairs": no business has both
        await NewTrait(manager, new { name = "chairs", kind = "number", groupId = garages.Id });
        var business = await NewBusiness(manager, salons.Id);
        var own = await NewTrait(manager, new { name = "Owner speaks Russian", kind = "yes_no", prospectId = business.Id });
        Assert.Equal("business", own.Scope);

        Assert.Contains("already a characteristic", await Message(await manager.PostJson("/api/prospect-traits", new { name = parkingName.ToUpper(), kind = "text" })));
        Assert.Contains("already a characteristic", await Message(await manager.PostJson("/api/prospect-traits", new { name = parkingName, kind = "yes_no", groupId = salons.Id })));
        Assert.Contains("already a characteristic", await Message(await manager.PostJson("/api/prospect-traits", new { name = "CHAIRS", kind = "yes_no", prospectId = business.Id })));
        Assert.Contains("already a characteristic", await Message(await manager.PostJson("/api/prospect-traits", new { name = "Chairs", kind = "yes_no" })));
        Assert.Contains("at least two options", await Message(await manager.PostJson("/api/prospect-traits", new { name = "Style", kind = "choice", options = new[] { "Modern" } })));
        Assert.Contains("kind is one of", await Message(await manager.PostJson("/api/prospect-traits", new { name = "Odd", kind = "date" })));

        var viewer = await app.ClientFor(CrmApp.Viewer);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostJson("/api/prospect-traits", new { name = "Nope", kind = "yes_no" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PutJson($"/api/prospects/{business.Id}/traits/{parking.Id}", new { value = "yes" })).StatusCode);
        // Everyone reads them
        Assert.Contains(await (await viewer.GetAsync("/api/prospect-traits")).Read<List<Trait>>(), t => t.Id == parking.Id);

        // The business has the shared one, its group's and its own, not the other group's
        var traits = await (await manager.GetAsync($"/api/prospects/{business.Id}/traits")).Read<List<BusinessTrait>>();
        Assert.Equal(new[] { parking.Id, chairs.Id, own.Id }.Order(), traits.Select(t => t.TraitId).Order());
        Assert.All(traits, t => Assert.Null(t.Value));
    }

    [Fact]
    public async Task Each_business_is_marked_yes_no_or_not_checked_and_the_list_filters_by_it()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var group = await NewGroup(manager);
        var parking = await NewTrait(manager, new { name = Unique("Parking"), kind = "yes_no" });
        var style = await NewTrait(manager, new { name = Unique("Style"), kind = "choice", options = new[] { "Modern", "Classic", "modern" }, groupId = group.Id });
        Assert.Equal(["Modern", "Classic"], style.Options);
        var staff = await NewTrait(manager, new { name = Unique("Staff"), kind = "number" });
        var a = await NewBusiness(manager, group.Id);
        var b = await NewBusiness(manager, group.Id);
        var c = await NewBusiness(manager);

        await Set(manager, a.Id, parking.Id, "yes");
        await Set(manager, b.Id, parking.Id, "no");
        await Set(manager, a.Id, style.Id, "classic");
        var traits = await Set(manager, a.Id, staff.Id, "4,5");
        Assert.Equal("4.5", traits.Single(t => t.TraitId == staff.Id).Value);
        Assert.Equal("Classic", traits.Single(t => t.TraitId == style.Id).Value);
        Assert.Equal("Sarah Chen", traits.Single(t => t.TraitId == parking.Id).UpdatedBy);

        Assert.Contains("is yes or no", await Message(await manager.PutJson($"/api/prospects/{a.Id}/traits/{parking.Id}", new { value = "maybe" })));
        Assert.Contains("one of: Modern, Classic", await Message(await manager.PutJson($"/api/prospects/{a.Id}/traits/{style.Id}", new { value = "Retro" })));
        Assert.Contains("is a number", await Message(await manager.PutJson($"/api/prospects/{a.Id}/traits/{staff.Id}", new { value = "many" })));
        // A business outside the group does not have the group's characteristic
        Assert.Contains("does not have that", await Message(await manager.PutJson($"/api/prospects/{c.Id}/traits/{style.Id}", new { value = "Modern" })));

        var yes = await Filtered(manager, parking.Id, "yes");
        Assert.Contains(a.Id, yes);
        Assert.DoesNotContain(b.Id, yes);
        Assert.Contains(b.Id, await Filtered(manager, parking.Id, "no"));
        var notChecked = await Filtered(manager, parking.Id, "not_checked");
        Assert.Contains(c.Id, notChecked);
        Assert.DoesNotContain(a.Id, notChecked);
        Assert.DoesNotContain(b.Id, notChecked);
        // Only the group's businesses can be "not checked" for its characteristic
        var styleNotChecked = await Filtered(manager, style.Id, "not_checked");
        Assert.Contains(b.Id, styleNotChecked);
        Assert.DoesNotContain(c.Id, styleNotChecked);
        Assert.Equal([a.Id], await Filtered(manager, style.Id, "classic"));
        Assert.Contains("is yes or no", await Message(await manager.GetAsync($"/api/prospects?traitId={parking.Id}&traitValue=perhaps")));

        // Counts on the card; clearing makes it "not checked" again
        var card = await (await manager.GetAsync($"/api/prospects/{a.Id}")).Read<Business>();
        Assert.Equal(3, card.TraitsChecked);
        Assert.True(card.TraitsTotal >= 3);
        await Set(manager, a.Id, parking.Id, "");
        Assert.Contains(a.Id, await Filtered(manager, parking.Id, "not_checked"));
        var listed = (await (await manager.GetAsync("/api/prospect-traits")).Read<List<Trait>>()).Single(t => t.Id == parking.Id);
        Assert.Equal(1, listed.Checked);
    }

    [Fact]
    public async Task Changing_a_characteristic_keeps_what_businesses_have_and_deleting_it_removes_that()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var style = await NewTrait(manager, new { name = Unique("Style"), kind = "choice", options = new[] { "Modern", "Classic" } });
        var business = await NewBusiness(manager);
        await Set(manager, business.Id, style.Id, "Modern");

        Assert.Contains("kind can change only", await Message(await manager.PutJson($"/api/prospect-traits/{style.Id}", new { name = style.Name, kind = "text" })));
        Assert.Contains("option you removed", await Message(await manager.PutJson($"/api/prospect-traits/{style.Id}", new { name = style.Name, kind = "choice", options = new[] { "Classic", "Retro" } })));
        var group = await NewGroup(manager);
        Assert.Contains("cannot change", await Message(await manager.PutJson($"/api/prospect-traits/{style.Id}", new { name = style.Name, kind = "choice", options = new[] { "Modern", "Classic" }, groupId = group.Id })));

        var renamed = await (await manager.PutJson($"/api/prospect-traits/{style.Id}", new { name = "Look", kind = "choice", options = new[] { "MODERN", "Classic", "Retro" } })).Read<Trait>();
        Assert.Equal("Look", renamed.Name);
        var value = (await (await manager.GetAsync($"/api/prospects/{business.Id}/traits")).Read<List<BusinessTrait>>()).Single(t => t.TraitId == style.Id);
        Assert.Equal("MODERN", value.Value);

        Assert.Equal(HttpStatusCode.NoContent, (await manager.DeleteAsync($"/api/prospect-traits/{style.Id}")).StatusCode);
        Assert.DoesNotContain(await (await manager.GetAsync($"/api/prospects/{business.Id}/traits")).Read<List<BusinessTrait>>(), t => t.TraitId == style.Id);

        // Deleting the business takes its own characteristics with it
        var own = await NewTrait(manager, new { name = "Own", kind = "text", prospectId = business.Id });
        Assert.Equal(HttpStatusCode.NoContent, (await manager.DeleteAsync($"/api/prospects/{business.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await manager.PutJson($"/api/prospect-traits/{own.Id}", new { name = "Own", kind = "text", prospectId = business.Id })).StatusCode);
    }
}
