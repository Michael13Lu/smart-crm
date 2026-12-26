using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace SmartCRM.Tests;

/// <summary>ChatGPT connects to /mcp by signing in through the site (OAuth with PKCE) instead of a key.</summary>
public class McpOAuthTests(CrmApp app) : IClassFixture<CrmApp>
{
    private const string Verifier = "a-long-enough-verifier-that-only-the-assistant-knows-0123";
    private static readonly string Challenge = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(Verifier)));

    private record Rights(bool Notes, bool Businesses, bool Tasks, bool Orders, bool Requests, bool Jobs);
    private record TokenInfo(Guid Id, string Name, Rights Rights, DateTime? ExpiresAt);

    /// <summary>A return address of its own per test, so tests do not share a connection.</summary>
    private static string NewRedirect() => $"https://chatgpt.com/connector/oauth/{Guid.NewGuid():N}";

    private async Task<string> Register(string redirect)
    {
        var res = await app.CreateClient().PostJson("/oauth/register", new { client_name = "Your Bank", redirect_uris = new[] { redirect } });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var body = await res.Read<JsonElement>();
        Assert.Equal("ChatGPT", body.GetProperty("client_name").GetString()); // not what the app calls itself
        return body.GetProperty("client_id").GetString()!;
    }

    private static object Ask(string clientId, string redirect, string? challenge = null, string method = "S256", string? resource = "http://localhost/mcp", object? rights = null) => new
    {
        clientId, redirectUri = redirect, responseType = "code", codeChallenge = challenge ?? Challenge, codeChallengeMethod = method,
        resource, state = "st&1", rights,
    };

    private static async Task<string> Approve(HttpClient user, string clientId, string redirect, object? rights = null)
    {
        var res = await user.PostJson("/api/oauth/approve", Ask(clientId, redirect, rights: rights));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var to = (await res.Read<JsonElement>()).GetProperty("redirectTo").GetString()!;
        Assert.StartsWith(redirect + "?", to);
        var query = QueryHelpers.ParseQuery(new Uri(to).Query);
        Assert.Equal("st&1", query["state"]);
        Assert.Equal("http://localhost", query["iss"]);
        return query["code"]!;
    }

    private Task<HttpResponseMessage> Exchange(string clientId, string redirect, string code, string verifier = Verifier, string resource = "http://localhost/mcp") =>
        app.CreateClient().PostAsync("/oauth/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code", ["client_id"] = clientId, ["redirect_uri"] = redirect,
            ["code"] = code, ["code_verifier"] = verifier, ["resource"] = resource,
        }));

    private static async Task<string> Error(HttpResponseMessage res)
    {
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        return (await res.Read<JsonElement>()).GetProperty("error").GetString()!;
    }

    private async Task<HttpStatusCode> Ping(string token)
    {
        var c = app.CreateClient();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        c.DefaultRequestHeaders.Add("Origin", "https://chatgpt.com");
        return (await c.PostJson("/mcp", new { jsonrpc = "2.0", id = 1, method = "ping" })).StatusCode;
    }

    [Fact]
    public async Task An_assistant_finds_the_way_to_sign_in_from_the_refusal()
    {
        var client = app.CreateClient();
        var refused = await client.PostJson("/mcp", new { jsonrpc = "2.0", id = 1, method = "initialize" });
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        Assert.Contains("resource_metadata=\"http://localhost/.well-known/oauth-protected-resource\"", refused.Headers.WwwAuthenticate.ToString());

        foreach (var path in new[] { "", "/mcp" })
        {
            var resource = await (await client.GetAsync("/.well-known/oauth-protected-resource" + path)).Read<JsonElement>();
            Assert.Equal("http://localhost/mcp", resource.GetProperty("resource").GetString());
            Assert.Equal("http://localhost", resource.GetProperty("authorization_servers")[0].GetString());
        }
        var server = await (await client.GetAsync("/.well-known/oauth-authorization-server")).Read<JsonElement>();
        Assert.Equal("http://localhost", server.GetProperty("issuer").GetString());
        Assert.EndsWith("/connect", server.GetProperty("authorization_endpoint").GetString());
        Assert.Equal("S256", server.GetProperty("code_challenge_methods_supported")[0].GetString());
    }

    [Fact]
    public async Task The_user_allows_it_and_the_token_works_like_a_key_until_it_ends_or_is_revoked()
    {
        var redirect = NewRedirect();
        var clientId = await Register(redirect);
        var manager = await app.ClientFor(CrmApp.Manager);

        var info = await (await manager.PostJson("/api/oauth/check", Ask(clientId, redirect))).Read<JsonElement>();
        Assert.Equal("ChatGPT", info.GetProperty("app").GetString());
        Assert.Contains("error=access_denied", info.GetProperty("denyUrl").GetString());

        var res = await Exchange(clientId, redirect, await Approve(manager, clientId, redirect, new { notes = true, tasks = true, requests = true, jobs = true }));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.True(res.Headers.CacheControl!.NoStore);
        var answer = await res.Read<JsonElement>();
        Assert.Equal("Bearer", answer.GetProperty("token_type").GetString());
        var token = answer.GetProperty("access_token").GetString()!;
        Assert.Equal(HttpStatusCode.OK, await Ping(token));

        // Listed in Settings with exactly the rights given
        var hash = API.Controllers.AccessTokensController.HashOf(token);
        var id = Guid.Empty;
        await app.WithDb(async db => id = (await db.AccessTokens.SingleAsync(t => t.Hash == hash)).Id);
        var listed = (await (await manager.GetAsync("/api/tokens")).Read<List<TokenInfo>>()).Single(t => t.Id == id);
        Assert.Equal(("ChatGPT", new Rights(true, false, true, false, true, true)), (listed.Name, listed.Rights));
        Assert.InRange(listed.ExpiresAt!.Value, DateTime.UtcNow.AddDays(89), DateTime.UtcNow.AddDays(91));

        // Connecting again replaces it: one entry, the old token stops
        var again = await (await Exchange(clientId, redirect, await Approve(manager, clientId, redirect))).Read<JsonElement>();
        var second = again.GetProperty("access_token").GetString()!;
        Assert.Equal(HttpStatusCode.Unauthorized, await Ping(token));
        Assert.Equal(HttpStatusCode.OK, await Ping(second));
        listed = (await (await manager.GetAsync("/api/tokens")).Read<List<TokenInfo>>()).Single(t => t.Id == id);
        Assert.Equal(new Rights(false, false, false, false, false, false), listed.Rights);

        await app.WithDb(async db => (await db.AccessTokens.SingleAsync(t => t.Id == id)).ExpiresAt = DateTime.UtcNow.AddMinutes(-1));
        Assert.Equal(HttpStatusCode.Unauthorized, await Ping(second));
        await app.WithDb(async db => (await db.AccessTokens.SingleAsync(t => t.Id == id)).ExpiresAt = DateTime.UtcNow.AddDays(1));
        Assert.Equal(HttpStatusCode.OK, await Ping(second));
        Assert.Equal(HttpStatusCode.NoContent, (await manager.DeleteAsync($"/api/tokens/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await Ping(second));
    }

    [Fact]
    public async Task A_code_works_once_and_only_for_who_asked()
    {
        var redirect = NewRedirect();
        var clientId = await Register(redirect);
        var other = NewRedirect();
        var otherClient = await Register(other);
        var manager = await app.ClientFor(CrmApp.Manager);

        // A wrong try spends the code
        var code = await Approve(manager, clientId, redirect);
        Assert.Equal("invalid_grant", await Error(await Exchange(clientId, redirect, code, verifier: new string('x', 50))));
        Assert.Equal("invalid_grant", await Error(await Exchange(clientId, redirect, code)));

        Assert.Equal("invalid_grant", await Error(await Exchange(otherClient, redirect, await Approve(manager, clientId, redirect))));
        Assert.Equal("invalid_grant", await Error(await Exchange(clientId, other, await Approve(manager, clientId, redirect))));
        Assert.Equal("invalid_target", await Error(await Exchange(clientId, redirect, await Approve(manager, clientId, redirect), resource: "https://evil.example/mcp")));

        code = await Approve(manager, clientId, redirect);
        await app.WithDb(db => db.AssistantCodes.ExecuteUpdateAsync(s => s.SetProperty(c => c.ExpiresAt, DateTime.UtcNow.AddSeconds(-1))));
        Assert.Equal("invalid_grant", await Error(await Exchange(clientId, redirect, code)));

        // Two at once: one token
        code = await Approve(manager, clientId, redirect);
        var both = await Task.WhenAll(Exchange(clientId, redirect, code), Exchange(clientId, redirect, code));
        Assert.Single(both, r => r.StatusCode == HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("https://evil.example/connector_platform_oauth_redirect")]
    [InlineData("http://chatgpt.com/connector_platform_oauth_redirect")]
    [InlineData("https://chatgpt.com.evil.example/connector_platform_oauth_redirect")]
    [InlineData("https://chatgpt.com@evil.example/connector_platform_oauth_redirect")]
    [InlineData("https://chatgpt.com:8443/connector_platform_oauth_redirect")]
    [InlineData("https://chatgpt.com/connector/oauth/../../share/x")]
    [InlineData("https://chatgpt.com/connector_platform_oauth_redirect?next=https://evil.example")]
    [InlineData("https://chatgpt.com/share/x")]
    [InlineData("javascript:alert(1)")]
    public async Task Only_known_assistants_can_register(string redirect) =>
        Assert.Equal("invalid_redirect_uri", await Error(await app.CreateClient().PostJson("/oauth/register", new { redirect_uris = new[] { redirect } })));

    [Fact]
    public async Task A_wrong_request_never_gets_a_code()
    {
        var redirect = NewRedirect();
        var clientId = await Register(redirect);
        var manager = await app.ClientFor(CrmApp.Manager);

        Assert.Equal(HttpStatusCode.Unauthorized, (await app.CreateClient().PostJson("/api/oauth/approve", Ask(clientId, redirect))).StatusCode);
        foreach (var wrong in new[]
        {
            Ask(clientId, NewRedirect()),                              // not the address it registered
            Ask(clientId[..^2] + "xx", redirect),                      // not an id of ours
            Ask("scrmc_x", redirect),
            Ask(clientId, redirect, challenge: ""),
            Ask(clientId, redirect, method: "plain"),
            Ask(clientId, redirect, resource: "https://evil.example/mcp"),
        })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostJson("/api/oauth/check", wrong)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostJson("/api/oauth/approve", wrong)).StatusCode);
        }
    }
}
