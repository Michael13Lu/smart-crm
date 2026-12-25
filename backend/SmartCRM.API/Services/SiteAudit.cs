using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace SmartCRM.API.Services;

/// <summary>A downloaded page: where it ended up after redirects, and its HTML (cut to a size limit).</summary>
public sealed record FetchedPage(Uri FinalUrl, int StatusCode, string Html);

/// <summary>Downloads a business's public website. A fake in tests.</summary>
public interface ISiteFetcher
{
    Task<FetchedPage> FetchAsync(Uri url, CancellationToken ct = default);
}

/// <summary>What the website check found. Booleans are null when the site could not be read.</summary>
public sealed record SiteAuditResult(
    bool Reachable, Uri? FinalUrl, bool? Https, bool? MobileFriendly, bool? HasBooking, bool? HasContactForm,
    bool? HasWhatsApp, int? CopyrightYear, string? Error);

/// <summary>
/// Opens the site like a visitor would and notes what a small business usually misses:
/// HTTPS, a mobile layout, online booking, a contact form, a WhatsApp button, a recent update.
/// </summary>
public sealed class SiteAuditor(ISiteFetcher fetcher)
{
    private static readonly string[] BookingMarks =
    [
        "קביעת תור", "לקבוע תור", "זימון תור", "הזמנת תור", "הזמן תור", "קבע תור", "קבעו תור", "תור אונליין",
        "запись онлайн", "записаться", "book now", "book online", "book an appointment", "booking", "appointment",
    ];

    /// <summary>Booking services: their widgets are loaded by scripts, so these are looked for in the scripts too.</summary>
    private static readonly string[] BookingServices =
    [
        "calendly.com", "setmore.com", "simplybook", "booksy.com", "fresha.com", "mindbodyonline", "tor4you", "easytor",
        "myvisit", "bookme.co.il", "vcita",
    ];

    /// <summary>What a visitor does not see: scripts, styles and comments (one cut off at the end of the page too).</summary>
    private static readonly Regex NotShown = new(@"<(script|style)\b[^>]*>.*?(?:</\1\s*>|\z)|<!--.*?(?:-->|\z)",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly string[] FormMarks =
        ["<textarea", "type=\"tel\"", "type='tel'", "type=tel", "type=\"email\"", "type='email'", "wpcf7", "elementor-form", "contact-form", "gform_"];

    private static readonly string[] WhatsAppMarks = ["wa.me/", "api.whatsapp.com", "whatsapp://", "web.whatsapp.com/send", "chat.whatsapp.com"];

    public async Task<SiteAuditResult> AuditAsync(string website, CancellationToken ct = default)
    {
        if (!TryNormalize(website, out var url)) return Failed("Not a web address");
        FetchedPage page;
        try { page = await fetcher.FetchAsync(url, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // https first; many small-business sites still answer only on http
            if (url.Scheme == Uri.UriSchemeHttps && !website.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                try { page = await fetcher.FetchAsync(new UriBuilder(url) { Scheme = Uri.UriSchemeHttp, Port = -1 }.Uri, ct); }
                catch (Exception ex2) when (ex2 is not OperationCanceledException || !ct.IsCancellationRequested) { return Failed(Describe(ex2)); }
            }
            else return Failed(Describe(ex));
        }
        if (page.StatusCode >= 400) return Failed($"The site answers with error {page.StatusCode}");
        return Analyze(page);
    }

    public static SiteAuditResult Analyze(FetchedPage page)
    {
        var html = page.Html;
        // Site builders (Wix) list every module they have, "bookings" too, in the scripts of every site
        var shown = NotShown.Replace(html, " ");
        bool In(string where, IEnumerable<string> marks) => marks.Any(m => where.Contains(m, StringComparison.OrdinalIgnoreCase));
        bool Has(IEnumerable<string> marks) => In(html, marks);
        return new SiteAuditResult(
            Reachable: true,
            FinalUrl: page.FinalUrl,
            Https: page.FinalUrl.Scheme == Uri.UriSchemeHttps,
            MobileFriendly: Regex.IsMatch(html, @"<meta[^>]+name\s*=\s*[""']?viewport", RegexOptions.IgnoreCase),
            HasBooking: In(shown, BookingMarks) || Has(BookingServices),
            HasContactForm: html.Contains("<form", StringComparison.OrdinalIgnoreCase) && Has(FormMarks),
            HasWhatsApp: Has(WhatsAppMarks),
            CopyrightYear: CopyrightYearOf(html),
            Error: null);
    }

    /// <summary>The latest year next to ©/copyright, e.g. "© 2014–2019" → 2019.</summary>
    public static int? CopyrightYearOf(string html)
    {
        int? best = null;
        foreach (Match m in Regex.Matches(html, @"(?:©|&copy;|&#169;|copyright)\s*(?:(?:19|20)\d{2}\s*(?:-|–|&ndash;)\s*)?((?:19|20)\d{2})", RegexOptions.IgnoreCase))
        {
            var y = int.Parse(m.Groups[1].Value);
            if (best is null || y > best) best = y;
        }
        return best;
    }

    /// <summary>"example.co.il", "www.x.com/page" → https://…; only http(s) on the standard ports.</summary>
    public static bool TryNormalize(string? website, out Uri url)
    {
        url = null!;
        var text = website?.Trim();
        if (string.IsNullOrEmpty(text)) return false;
        if (!text.Contains("://")) text = "https://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var u)) return false;
        if (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps) return false;
        if (!u.IsDefaultPort || !u.Host.Contains('.') || IPAddress.TryParse(u.Host.Trim('[', ']'), out _)) return false;
        url = u;
        return true;
    }

    private static string Describe(Exception ex) => ex switch
    {
        TaskCanceledException or TimeoutException => "The site did not answer in time",
        HttpRequestException { InnerException: SocketException } => "The site's address does not resolve or refuses connections",
        HttpRequestException h when h.Message.Contains("SSL", StringComparison.OrdinalIgnoreCase) => "The site's security certificate is broken",
        HttpRequestException h => Cut(h.Message, 200),
        _ => "The site could not be opened",
    };

    private static SiteAuditResult Failed(string error) => new(false, null, null, null, null, null, null, null, error);
    private static string Cut(string s, int max) => s.Length <= max ? s : s[..max];
}

/// <summary>
/// The real fetcher. Websites are typed in by users, so it only connects to public addresses
/// (no localhost, private networks or cloud metadata) and reads at most 1.5 MB.
/// </summary>
public sealed class SiteFetcher(HttpClient http) : ISiteFetcher
{
    private const int MaxBytes = 1_500_000;

    public async Task<FetchedPage> FetchAsync(Uri url, CancellationToken ct = default)
    {
        using var res = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        await using var stream = await res.Content.ReadAsStreamAsync(ct);
        var buffer = new byte[MaxBytes];
        var read = 0;
        int n;
        while (read < MaxBytes && (n = await stream.ReadAsync(buffer.AsMemory(read, MaxBytes - read), ct)) > 0) read += n;
        return new FetchedPage(res.RequestMessage?.RequestUri ?? url, (int)res.StatusCode, Encoding.UTF8.GetString(buffer, 0, read));
    }

    /// <summary>The handler: redirects allowed, but every connection goes to a public IP only.</summary>
    public static SocketsHttpHandler CreateHandler() => new()
    {
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = 5,
        ConnectTimeout = TimeSpan.FromSeconds(8),
        AutomaticDecompression = DecompressionMethods.All,
        ConnectCallback = async (ctx, ct) =>
        {
            if (ctx.DnsEndPoint.Port is not (80 or 443)) throw new HttpRequestException("Only ports 80 and 443 are allowed");
            var addresses = await Dns.GetHostAddressesAsync(ctx.DnsEndPoint.Host, ct);
            if (addresses.Length == 0 || addresses.Any(a => !IsPublic(a)))
                throw new HttpRequestException("The site's address is not a public internet address");
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(addresses, ctx.DnsEndPoint.Port, ct);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch { socket.Dispose(); throw; }
        },
    };

    public static bool IsPublic(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip)) return false;
        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = ip.GetAddressBytes();
            return !(b[0] == 0 || b[0] == 10 || b[0] == 127 || b[0] >= 224
                     || (b[0] == 100 && b[1] >= 64 && b[1] <= 127)   // carrier-grade NAT
                     || (b[0] == 169 && b[1] == 254)                  // link-local, cloud metadata
                     || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                     || (b[0] == 192 && b[1] == 168)
                     || (b[0] == 192 && b[1] == 0 && b[2] == 0)
                     || (b[0] == 198 && (b[1] == 18 || b[1] == 19)));
        }
        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var b = ip.GetAddressBytes();
            return !(ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast || ip.Equals(IPAddress.IPv6None)
                     || (b[0] & 0xFE) == 0xFC);                        // unique local fc00::/7
        }
        return false;
    }
}
