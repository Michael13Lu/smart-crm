using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SmartCRM.API.Services;

/// <summary>
/// Signing in to the MCP server through the site (OAuth 2.1: authorization code with PKCE), for assistants that
/// take no key — ChatGPT. The rules that need no database: addresses, which apps may connect, and their ids.
/// An app's id carries its signed return addresses, so registering (open to anyone) stores nothing.
/// </summary>
public class AssistantOAuth(IConfiguration config)
{
    public const string Scope = "crm";
    public static readonly TimeSpan CodeLife = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan TokenLife = TimeSpan.FromDays(90);
    private const string ClientPrefix = "scrmc_";
    private const int MaxRedirects = 5;

    /// <summary>The site: where the user signs in and allows the access.</summary>
    public static string FrontendUrl =>
        (Environment.GetEnvironmentVariable("FRONTEND_URL") is { Length: > 0 } url ? url : "http://localhost:3000").TrimEnd('/');

    /// <summary>The API's public address. The Host header is trusted only when the hosting gives no address (local work).</summary>
    public static string Issuer(HttpRequest request)
    {
        var url = Environment.GetEnvironmentVariable("PUBLIC_API_URL");
        if (string.IsNullOrEmpty(url)) url = Environment.GetEnvironmentVariable("RENDER_EXTERNAL_URL");
        return (string.IsNullOrEmpty(url) ? $"{request.Scheme}://{request.Host}" : url).TrimEnd('/');
    }

    public static string Resource(HttpRequest request) => $"{Issuer(request)}/mcp";

    /// <summary>
    /// The assistant a return address belongs to, or null when it is not one we know. Codes are sent only to these,
    /// so a made-up app cannot collect them. The name shown to the user comes from here, never from the app itself.
    /// </summary>
    public static string? AppOf(string? redirectUri)
    {
        if (redirectUri is null || redirectUri.Length > 300 || !Uri.TryCreate(redirectUri, UriKind.Absolute, out var uri)) return null;
        // Exactly as written: no "..", user name, port, query or fragment that would be read differently elsewhere
        if (uri.AbsoluteUri != redirectUri || uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort
            || uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0) return null;
        return uri.Host switch
        {
            "chatgpt.com" when uri.AbsolutePath == "/connector_platform_oauth_redirect"
                || (uri.AbsolutePath.StartsWith("/connector/oauth/", StringComparison.Ordinal) && uri.AbsolutePath.Length > "/connector/oauth/".Length) => "ChatGPT",
            "claude.ai" when uri.AbsolutePath == "/api/mcp/auth_callback" => "Claude",
            _ => null,
        };
    }

    /// <summary>An id for an app with these return addresses, or null when one of them is not allowed.</summary>
    public string? Register(IReadOnlyList<string?> redirectUris)
    {
        if (redirectUris.Count is 0 or > MaxRedirects || redirectUris.Any(u => AppOf(u) is null)) return null;
        var payload = Base64Url(JsonSerializer.SerializeToUtf8Bytes(redirectUris));
        return $"{ClientPrefix}{payload}.{Base64Url(Sign(payload))}";
    }

    /// <summary>True when we gave this id out and it was registered with exactly this return address.</summary>
    public bool Knows(string? clientId, string? redirectUri)
    {
        if (clientId is null || clientId.Length > 3000 || AppOf(redirectUri) is null || !clientId.StartsWith(ClientPrefix, StringComparison.Ordinal)) return false;
        var parts = clientId[ClientPrefix.Length..].Split('.');
        if (parts.Length != 2) return false;
        var given = Encoding.ASCII.GetBytes(parts[1]);
        var right = Encoding.ASCII.GetBytes(Base64Url(Sign(parts[0])));
        if (!CryptographicOperations.FixedTimeEquals(given, right)) return false;
        // Signed by us, so it decodes
        var base64 = parts[0].Replace('-', '+').Replace('_', '/');
        var uris = JsonSerializer.Deserialize<string[]>(Convert.FromBase64String(base64.PadRight(base64.Length + (4 - base64.Length % 4) % 4, '=')))!;
        return uris.Contains(redirectUri, StringComparer.Ordinal);
    }

    /// <summary>A PKCE S256 challenge: 32 bytes in base64url.</summary>
    public static bool IsChallenge(string? s) => s is { Length: 43 } && s.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    public static bool Proves(string? verifier, string challenge) =>
        verifier is { Length: >= 43 and <= 128 }
        && CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(Base64Url(SHA256.HashData(Encoding.UTF8.GetBytes(verifier)))), Encoding.ASCII.GetBytes(challenge));

    /// <summary>A new random secret (256 bits) with a prefix.</summary>
    public static string NewSecret(string prefix) => prefix + Base64Url(RandomNumberGenerator.GetBytes(32));

    private byte[] Sign(string payload) =>
        HMACSHA256.HashData(Encoding.UTF8.GetBytes(config["Jwt:Secret"]!), Encoding.UTF8.GetBytes("assistant-oauth-client:" + payload));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
