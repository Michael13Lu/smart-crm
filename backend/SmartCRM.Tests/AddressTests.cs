using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using SmartCRM.API.Controllers;
using SmartCRM.API.Services;

namespace SmartCRM.Tests;

/// <summary>City and street suggestions for the business form, and the country of a business.</summary>
public class AddressTests(CrmApp app) : IClassFixture<CrmApp>
{
    private static string Url(string path, params (string Key, string Value)[] q) =>
        path + "?" + string.Join("&", q.Select(x => $"{x.Key}={Uri.EscapeDataString(x.Value)}"));

    [Fact]
    public async Task Cities_are_suggested_by_hebrew_or_english_name_starting_matches_first()
    {
        var viewer = await app.ClientFor(CrmApp.Viewer); // anyone signed in may look up a city
        var he = await (await viewer.GetAsync(Url("/api/address/cities", ("q", "חול")))).Read<List<CitySuggestionDto>>();
        Assert.Equal(["חולון", "גבעת חולון"], he.Select(c => c.Name)); // starts with, then contains
        var en = await (await viewer.GetAsync(Url("/api/address/cities", ("q", "tel-aviv")))).Read<List<CitySuggestionDto>>();
        Assert.Equal("תל אביב - יפו", Assert.Single(en).Name);
        Assert.Empty(await (await viewer.GetAsync(Url("/api/address/cities", ("q", "")))).Read<List<CitySuggestionDto>>());

        var anonymous = app.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Url("/api/address/cities", ("q", "חול")))).StatusCode);
    }

    [Fact]
    public async Task Abroad_cities_come_from_the_bundled_list_bigger_first()
    {
        var viewer = await app.ClientFor(CrmApp.Viewer);
        async Task<List<CitySuggestionDto>> Cities(string q, string country) =>
            await (await viewer.GetAsync(Url("/api/address/cities", ("q", q), ("country", country)))).Read<List<CitySuggestionDto>>();

        var canada = await Cities("to", "Canada");
        Assert.Equal("Toronto", canada[0].Name);
        Assert.Equal("", canada[0].NameEn); // matched the name itself
        Assert.InRange(canada.Count, 2, AddressBook.MaxSuggestions);

        var russian = await Cities("Торо", "Canada"); // a Russian spelling finds it too, and is shown beside it
        Assert.Equal(("Toronto", "Торонто"), (russian[0].Name, russian[0].NameEn));
        Assert.Equal("Moscow", (await Cities("москва", "Россия"))[0].Name);
        Assert.Equal("Montréal", (await Cities("montreal", "Canada"))[0].Name); // without the accent

        Assert.Empty(await Cities("to", "Narnia")); // a country not in the list
        Assert.Equal("חולון", (await Cities("חול", "ישראל"))[0].Name); // Israel still uses its register
    }

    [Fact]
    public void World_cities_start_matches_first_then_contains_each_by_size()
    {
        var world = new WorldCities(() =>
        [
            "# comment",
            "DE\t100\tAltdorf\t",
            "DE\t5000\tNeustadt\tНойштадт",
            "DE\t9000\tNeuburg\t",
            "DE\t700\tNeustadt\t", // a smaller namesake is not repeated
            "FR\t1\tNeuville\t",
        ]);
        Assert.Equal(["Neuburg", "Neustadt"], world.Find("de", "neu").Select(c => c.Name));
        Assert.Equal(["Neustadt", "Altdorf"], world.Find("DE", "t").Select(c => c.Name)); // contains, bigger first
        Assert.Equal(new CityMatch("Neustadt", "Нойштадт"), Assert.Single(world.Find("DE", "ной")));
        Assert.Empty(world.Find("IT", "neu"));
        Assert.Empty(world.Find("DE", " "));
    }

    [Fact]
    public async Task Streets_come_from_the_chosen_city_and_are_read_once()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var before = app.Addresses.StreetCalls;
        var holon = await (await manager.GetAsync(Url("/api/address/streets", ("city", "חולון"), ("q", "סוקו")))).Read<List<string>>();
        Assert.Equal(["סוקולוב", "סוקולוב פינת ויצמן"], holon);
        // The English name finds the same city; the list is not fetched again.
        var again = await (await manager.GetAsync(Url("/api/address/streets", ("city", "Holon"), ("q", "הרצ")))).Read<List<string>>();
        Assert.Equal(["הרצל"], again);
        Assert.Equal(before + 1, app.Addresses.StreetCalls);
        // A city the register does not know: no suggestions, no error.
        Assert.Empty(await (await manager.GetAsync(Url("/api/address/streets", ("city", "Berlin"), ("q", "ה")))).Read<List<string>>());
    }

    [Fact]
    public async Task When_the_register_is_down_there_are_no_suggestions_and_no_error()
    {
        var source = new FakeAddressSource { Down = true };
        var book = new AddressBook(source, NullLogger<AddressBook>.Instance);
        Assert.Empty(await book.CitiesAsync("חול"));
        Assert.Empty(await book.StreetsAsync("חולון", "סוק"));
        source.Down = false;
        Assert.Equal("חולון", (await book.CitiesAsync("חולון"))[0].Name); // a failure is not cached
    }

    [Fact]
    public void Names_match_without_quotes_dashes_or_extra_spaces()
    {
        Assert.Equal(AddressBook.Key("Tel Aviv - Yafo"), AddressBook.Key("tel  aviv yafo"));
        Assert.Equal(AddressBook.Key("קריית מוצקין"), AddressBook.Key(" קריית  מוצקין "));
        Assert.Equal("ר ג", AddressBook.Key("ר\"ג"));
        Assert.Equal(AddressBook.MaxSuggestions, AddressBook.Match(Enumerable.Range(0, 30).Select(i => $"street {i}"), "street", s => s).Count);
    }

    [Fact]
    public async Task A_business_keeps_its_country()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var name = $"TEST — Abroad {Guid.NewGuid():N}"[..30];
        var created = await (await manager.PostJson("/api/prospects", new { name, country = "Germany", city = "Berlin" })).Read<ProspectDto>();
        Assert.Equal("Germany", created.Country);
        var local = await (await manager.PostJson("/api/prospects", new { name = name + "2", city = "חולון" })).Read<ProspectDto>();
        Assert.Null(local.Country); // empty means Israel
    }
}
