using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace SmartCRM.Tests;

/// <summary>Assistants leave requests to change Smart CRM; the developer's key reads and answers them.</summary>
public class McpDevRequestTests(CrmApp app) : IClassFixture<CrmApp>
{
    private record TokenInfo(Guid Id);
    private record CreatedToken(TokenInfo Info, string Token);

    private async Task<(HttpClient Client, Guid Id)> Key(HttpClient owner, string name, bool requests)
    {
        var made = await (await owner.PostJson("/api/tokens", new { name, rights = new { requests } })).Read<CreatedToken>();
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", made.Token);
        return (client, made.Info.Id);
    }

    private static async Task<(string Text, bool IsError)> Call(HttpClient c, string tool, object arguments)
    {
        var message = JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name = tool, arguments } });
        var res = await c.PostAsync("/mcp", new StringContent(message, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var result = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement.GetProperty("result");
        return (result.GetProperty("content")[0].GetProperty("text").GetString()!, result.GetProperty("isError").GetBoolean());
    }

    private static async Task<JsonElement> Ok(HttpClient c, string tool, object arguments)
    {
        var (text, failed) = await Call(c, tool, arguments);
        Assert.False(failed, text);
        return JsonDocument.Parse(text).RootElement;
    }

    private static async Task<string> Fails(HttpClient c, string tool, object arguments)
    {
        var (text, failed) = await Call(c, tool, arguments);
        Assert.True(failed, text);
        return text;
    }

    private static async Task<List<JsonElement>> Listed(HttpClient c, string status) =>
        (await Ok(c, "list_dev_requests", new { status })).GetProperty("requests").EnumerateArray().ToList();

    [Fact]
    public async Task A_request_goes_to_the_developer_and_the_answer_comes_back()
    {
        var owner = await app.ClientFor(CrmApp.Manager);
        var (gpt, gptId) = await Key(owner, "ChatGPT", requests: true);
        var (developer, _) = await Key(owner, "Claude Code", requests: true);
        var title = $"Цены в демо {Guid.NewGuid():N}";
        var idea = new { title, what = "Блок с ценами после услуг", why = "Клиент сразу спрашивает цену", place = "demo page", priority = "high" };

        var id = (await Ok(gpt, "leave_dev_request", idea)).GetProperty("id").GetString()!;
        // The same idea again is not saved twice
        var again = await Ok(gpt, "leave_dev_request", idea);
        Assert.False(again.GetProperty("saved").GetBoolean());
        Assert.Equal(id, again.GetProperty("request").GetProperty("id").GetString());

        var seen = (await Listed(developer, "open")).Single(r => r.GetProperty("id").GetString() == id);
        Assert.Equal(("ChatGPT", "high", "new", "Блок с ценами после услуг"), (seen.GetProperty("from").GetString(), seen.GetProperty("priority").GetString(),
            seen.GetProperty("status").GetString(), seen.GetProperty("what").GetString()));

        // Who left it does not decide on it; a refusal needs a reason
        Assert.Contains("yourself", await Fails(gpt, "answer_dev_request", new { id, status = "accepted" }));
        Assert.Contains("Give answer", await Fails(developer, "answer_dev_request", new { id, status = "declined" }));
        await Ok(developer, "answer_dev_request", new { id, status = "declined", answer = "Цены лучше давать после заявки" });

        Assert.DoesNotContain(await Listed(gpt, "open"), r => r.GetProperty("id").GetString() == id);
        var answered = (await Listed(gpt, "declined")).Single(r => r.GetProperty("id").GetString() == id);
        Assert.Equal("Цены лучше давать после заявки", answered.GetProperty("answer").GetString());

        // Reconnecting the assistant removes its old key, not what it left
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/tokens/{gptId}")).StatusCode);
        Assert.Contains(await Listed(developer, "all"), r => r.GetProperty("id").GetString() == id && r.GetProperty("from").GetString() == "ChatGPT");
    }

    [Fact]
    public async Task Requests_need_the_right_and_stay_with_their_owner()
    {
        var owner = await app.ClientFor(CrmApp.Manager);
        var (reader, _) = await Key(owner, "Reader", requests: false);
        var (gpt, _) = await Key(owner, "ChatGPT", requests: true);
        var (stranger, _) = await Key(await app.ClientFor(CrmApp.Viewer), "Muse", requests: true);
        var title = $"Idea {Guid.NewGuid():N}";
        Assert.Contains("may not", await Fails(reader, "leave_dev_request", new { title, what = "x", why = "y" }));
        Assert.Contains("why", await Fails(gpt, "leave_dev_request", new { title, what = "x" }));
        Assert.Contains("150", await Fails(gpt, "leave_dev_request", new { title = new string('a', 151), what = "x", why = "y" }));
        Assert.Contains("priority", await Fails(gpt, "leave_dev_request", new { title, what = "x", why = "y", priority = "now" }));

        var id = (await Ok(gpt, "leave_dev_request", new { title, what = "x", why = "y" })).GetProperty("id").GetString()!;
        Assert.Contains("may not", await Fails(reader, "answer_dev_request", new { id, status = "accepted" }));
        Assert.DoesNotContain(await Listed(stranger, "all"), r => r.GetProperty("id").GetString() == id);
        Assert.Contains("No request", await Fails(stranger, "answer_dev_request", new { id, status = "accepted" }));
        Assert.Contains("status must be", await Fails(gpt, "list_dev_requests", new { status = "later" }));
    }
}
