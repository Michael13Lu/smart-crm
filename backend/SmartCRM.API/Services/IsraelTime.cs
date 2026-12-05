namespace SmartCRM.API.Services;

/// <summary>
/// Meeting times are typed and shown in Israel time (the digest's zone, Asia/Jerusalem by default) and stored in UTC.
/// The conversion is done here, on the server, so summer time is handled by the time zone rules, not by the browser.
/// </summary>
public static class IsraelTime
{
    public static TimeZoneInfo Zone => DigestService.Zone;

    /// <summary>A wall-clock time in Israel → UTC. Null when that time does not exist (the hour skipped when summer time starts).</summary>
    public static DateTime? ToUtc(DateTime local)
    {
        var wall = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (Zone.IsInvalidTime(wall)) return null;
        return TimeZoneInfo.ConvertTimeToUtc(wall, Zone);
    }

    public static DateTime ToLocal(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone);

    public const string InvalidTime = "That time does not exist in Israel (the clocks move forward then). Pick another time.";
}
