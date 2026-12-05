using SmartCRM.API.Services;

namespace SmartCRM.Tests;

/// <summary>A small register of cities and streets; counts calls so tests can see the cache at work.</summary>
public sealed class FakeAddressSource : IAddressSource
{
    public List<IsraelCity> Cities { get; } =
    [
        new(6600, "חולון", "Holon"),
        new(5000, "תל אביב - יפו", "Tel Aviv - Yafo"),
        new(8300, "ראשון לציון", "Rishon Leziyyon"),
        new(1234, "גבעת חולון", ""),
        new(6200, "בת ים", "Bat Yam"),
    ];
    public Dictionary<int, List<string>> Streets { get; } = new()
    {
        [6600] = ["סוקולוב", "הרצל", "סוקולוב פינת ויצמן", "שדרות קוגל", "אילת"],
        [5000] = ["הרצל", "דיזנגוף"],
    };
    /// <summary>When true, every call fails as if data.gov.il were down.</summary>
    public bool Down { get; set; }
    public int CityCalls { get; private set; }
    public int StreetCalls { get; private set; }

    public Task<List<IsraelCity>> CitiesAsync(CancellationToken ct = default)
    {
        CityCalls++;
        if (Down) throw new HttpRequestException("down");
        return Task.FromResult(Cities.ToList());
    }

    public Task<List<string>> StreetsAsync(int cityCode, CancellationToken ct = default)
    {
        StreetCalls++;
        if (Down) throw new HttpRequestException("down");
        return Task.FromResult(Streets.GetValueOrDefault(cityCode, []).ToList());
    }
}
