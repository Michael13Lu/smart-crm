using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using SmartCRM.Core.Entities;

namespace SmartCRM.Tests;

/// <summary>The MCP server at /mcp: personal keys, the JSON-RPC handshake and the tools an assistant calls.</summary>
public class McpTests(CrmApp app) : IClassFixture<CrmApp>
{
    private record Rights(bool Notes, bool Businesses, bool Tasks);
    private record TokenInfo(Guid Id, string Name, string Hint, Rights Rights, DateTime? LastUsedAt);
    private record CreatedToken(TokenInfo Info, string Token);
    private record ProspectDto(Guid Id, string Name);
    private record BoardDto(Guid Id, string Title);
    private record NoteDto(Guid Id, string Text, string Source, bool InInbox);

    private static string Unique(string s) => $"{s} {Guid.NewGuid():N}"[..(s.Length + 9)];

    private async Task<string> NewKey(HttpClient owner, bool notes = false, bool businesses = false, string name = "Claude Code")
    {
        var res = await owner.PostJson("/api/tokens", new { name, rights = new { notes, businesses, tasks = false } });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Read<CreatedToken>()).Token;
    }

    private HttpClient Assistant(string? key)
    {
        var client = app.CreateClient();
        if (key is not null) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json, text/event-stream");
        return client;
    }

    private static Task<HttpResponseMessage> Send(HttpClient c, object message) =>
        c.PostAsync("/mcp", new StringContent(JsonSerializer.Serialize(message), Encoding.UTF8, "application/json"));

    private static async Task<JsonElement> Rpc(HttpClient c, string method, object? parameters = null)
    {
        var res = await Send(c, new { jsonrpc = "2.0", id = 7, method, @params = parameters ?? new { } });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("application/json", res.Content.Headers.ContentType?.MediaType);
        var body = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement.Clone();
        Assert.Equal(7, body.GetProperty("id").GetInt32());
        return body;
    }

    /// <summary>Calls a tool; returns its text and whether it reported a problem.</summary>
    private static async Task<(string Text, bool IsError)> Call(HttpClient c, string tool, object? arguments = null)
    {
        var body = await Rpc(c, "tools/call", new { name = tool, arguments = arguments ?? new { } });
        var result = body.GetProperty("result");
        return (result.GetProperty("content")[0].GetProperty("text").GetString()!, result.GetProperty("isError").GetBoolean());
    }

    [Fact]
    public async Task A_key_is_shown_once_listed_by_its_hint_and_revoked()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var res = await manager.PostJson("/api/tokens", new { name = "  Muse  " });
        var created = await res.Read<CreatedToken>();
        Assert.StartsWith("scrm_", created.Token);
        Assert.Equal("Muse", created.Info.Name);
        Assert.Equal(created.Token[^4..], created.Info.Hint);
        Assert.Equal(new Rights(false, false, false), created.Info.Rights); // a new key only reads

        var listed = await manager.GetStringAsync("/api/tokens");
        Assert.Contains(created.Info.Hint, listed);
        Assert.DoesNotContain(created.Token, listed);
        await app.WithDb(async db =>
        {
            var stored = db.AccessTokens.Single(t => t.Id == created.Info.Id);
            Assert.NotEqual(created.Token, stored.Hash);
            Assert.Equal(64, stored.Hash.Length);
            await Task.CompletedTask;
        });

        // Another user neither sees nor revokes it
        var viewer = await app.ClientFor(CrmApp.Viewer);
        Assert.DoesNotContain(created.Info.Hint, await viewer.GetStringAsync("/api/tokens"));
        Assert.Equal(HttpStatusCode.NotFound, (await viewer.DeleteAsync($"/api/tokens/{created.Info.Id}")).StatusCode);

        var assistant = Assistant(created.Token);
        await Rpc(assistant, "ping");
        Assert.Equal(HttpStatusCode.NoContent, (await manager.DeleteAsync($"/api/tokens/{created.Info.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(assistant, new { jsonrpc = "2.0", id = 1, method = "ping" })).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostJson("/api/tokens", new { name = " " })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.CreateClient().GetAsync("/api/tokens")).StatusCode);
    }

    [Fact]
    public async Task Only_a_key_opens_the_server_not_a_login_token_nor_a_disabled_account()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(Assistant(null), new { jsonrpc = "2.0", id = 1, method = "ping" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(Assistant("scrm_made_up"), new { jsonrpc = "2.0", id = 1, method = "ping" })).StatusCode);

        // The login token works for the API but not here
        var manager = await app.ClientFor(CrmApp.Manager);
        var login = Assistant(manager.DefaultRequestHeaders.Authorization!.Parameter);
        var res = await Send(login, new { jsonrpc = "2.0", id = 1, method = "ping" });
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        Assert.Contains("Bearer", res.Headers.WwwAuthenticate.ToString());

        // A page of another site cannot use the server through the browser
        var key = await NewKey(manager);
        var fromPage = Assistant(key);
        fromPage.DefaultRequestHeaders.Add("Origin", "https://evil.example");
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(fromPage, new { jsonrpc = "2.0", id = 1, method = "ping" })).StatusCode);

        // A disabled account's keys stop working
        var admin = await app.ClientFor(CrmApp.Admin);
        var email = $"mcp.{Guid.NewGuid():N}@example.com";
        var user = await (await admin.PostJson("/api/users", new { email, fullName = "Key Owner", password = "Start12345", role = "Viewer" })).Read<UserView>();
        var ownKey = await NewKey(await app.ClientFor(email, "Start12345"));
        await Rpc(Assistant(ownKey), "ping");
        await admin.PutJson($"/api/users/{user.Id}", new { isActive = false });
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(Assistant(ownKey), new { jsonrpc = "2.0", id = 1, method = "ping" })).StatusCode);
    }

    [Fact]
    public async Task The_handshake_lists_the_tools()
    {
        var assistant = Assistant(await NewKey(await app.ClientFor(CrmApp.Manager)));

        var init = (await Rpc(assistant, "initialize", new
        {
            protocolVersion = "2025-06-18",
            capabilities = new { },
            clientInfo = new { name = "test", version = "1" },
        })).GetProperty("result");
        Assert.Equal("2025-06-18", init.GetProperty("protocolVersion").GetString());
        Assert.Equal("smart-crm", init.GetProperty("serverInfo").GetProperty("name").GetString());
        Assert.True(init.GetProperty("capabilities").TryGetProperty("tools", out _));

        // An unknown version gets one the server speaks
        var other = (await Rpc(assistant, "initialize", new { protocolVersion = "1999-01-01" })).GetProperty("result");
        Assert.Contains(other.GetProperty("protocolVersion").GetString(), SmartCRM.API.Controllers.McpController.Versions);

        // Notifications get no answer
        Assert.Equal(HttpStatusCode.Accepted, (await Send(assistant, new { jsonrpc = "2.0", method = "notifications/initialized" })).StatusCode);

        var tools = (await Rpc(assistant, "tools/list")).GetProperty("result").GetProperty("tools").EnumerateArray()
            .ToDictionary(t => t.GetProperty("name").GetString()!);
        Assert.Equal(["add_business", "add_businesses", "add_card_argument", "add_characteristic", "add_group", "add_note", "add_order", "add_task", "add_vacancies", "check_website", "complete_task", "conclude_discussion",
            "convert_to_client", "get_brainstorm", "get_business", "get_check_queue", "get_demo", "get_income_summary", "get_outreach_queue",
            "get_today", "get_vacancy", "list_characteristics", "list_cvs", "list_demos", "list_diagrams", "list_discussions", "list_groups", "list_job_profiles", "list_job_searches", "list_orders", "list_prices", "list_tasks", "list_vacancies", "propose_characteristics", "read_diagram", "read_discussion", "record_contact", "reply_to_discussion", "run_job_search", "save_application", "save_demo", "save_job_profile", "save_outreach_draft", "save_price_draft",
            "search_businesses", "search_clients", "search_find_work", "search_notes", "set_characteristics", "start_discussion", "update_business", "update_order", "update_vacancy"], tools.Keys.Order());
        Assert.True(tools["list_characteristics"].GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
        Assert.True(tools["get_brainstorm"].GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
        Assert.True(tools["get_check_queue"].GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
        Assert.True(tools["get_income_summary"].GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
        Assert.True(tools["get_outreach_queue"].GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
        Assert.True(tools["list_groups"].GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
        foreach (var read in new[] { "list_cvs", "list_job_profiles", "list_job_searches", "list_vacancies", "get_vacancy", "list_prices", "list_discussions", "read_discussion", "list_demos", "get_demo", "search_clients", "list_orders", "search_find_work" })
            Assert.True(tools[read].GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
        Assert.True(tools["get_today"].GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
        foreach (var write in new[] { "add_business", "add_businesses", "update_business", "record_contact", "add_task", "complete_task", "add_group", "save_outreach_draft", "check_website", "convert_to_client", "add_order", "update_order", "add_characteristic", "set_characteristics", "propose_characteristics", "add_card_argument", "save_demo", "start_discussion", "reply_to_discussion", "conclude_discussion", "save_price_draft", "save_job_profile", "add_vacancies", "update_vacancy", "run_job_search", "save_application" })
        {
            Assert.False(tools[write].GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
            Assert.False(tools[write].GetProperty("annotations").GetProperty("destructiveHint").GetBoolean());
        }
        Assert.Equal("object", tools["add_businesses"].GetProperty("inputSchema").GetProperty("properties")
            .GetProperty("businesses").GetProperty("items").GetProperty("type").GetString());
        Assert.False(tools["add_note"].GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
        Assert.True(tools["read_diagram"].GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
        Assert.Equal("text", tools["add_note"].GetProperty("inputSchema").GetProperty("required")[0].GetString());

        var unknown = await Rpc(assistant, "resources/list");
        Assert.Equal(-32601, unknown.GetProperty("error").GetProperty("code").GetInt32());
        var badTool = await Rpc(assistant, "tools/call", new { name = "drop_everything" });
        Assert.Equal(-32602, badTool.GetProperty("error").GetProperty("code").GetInt32());

        var broken = await assistant.PostAsync("/mcp", new StringContent("{not json", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, broken.StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await assistant.GetAsync("/mcp")).StatusCode);
    }

    [Fact]
    public async Task An_assistant_reads_notes_diagrams_and_businesses_and_adds_a_note()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var p = await (await manager.PostJson("/api/prospects", new { name = Unique("Smile clinic"), city = "Holon" })).Read<ProspectDto>();
        await manager.PostJson("/api/notes", new { text = "Ask about no-shows on Fridays", prospectId = p.Id });
        await manager.PostJson("/api/notes", new { text = "Idea: WhatsApp reminder bot" });
        var board = await (await manager.PostJson("/api/boards", new
        {
            title = "Patient journey",
            prospectId = p.Id,
            data = new
            {
                nodes = new object[]
                {
                    new { id = "a", position = new { x = 0, y = 0 }, data = new { label = "Calls the clinic" } },
                    new { id = "b", position = new { x = 200, y = 0 }, data = new { label = "Nobody answers", tone = "problem" } },
                },
                edges = new object[] { new { id = "e", source = "a", target = "b", label = "busy hours" } },
            },
        })).Read<BoardDto>();
        // Another user's note never shows
        var viewer = await app.ClientFor(CrmApp.Viewer);
        await viewer.PostJson("/api/notes", new { text = "Viewer's private thought about WhatsApp" });

        var readOnly = Assistant(await NewKey(manager));
        var (inbox, _) = await Call(readOnly, "search_notes", new { view = "inbox", query = "whatsapp" });
        Assert.Contains("Idea: WhatsApp reminder bot", inbox);
        Assert.DoesNotContain("Viewer's private", inbox);
        var (forBusiness, _) = await Call(readOnly, "search_notes", new { businessId = p.Id.ToString() });
        Assert.Contains("no-shows", forBusiness);

        var (diagrams, _) = await Call(readOnly, "list_diagrams", new { businessId = p.Id.ToString() });
        Assert.Contains(board.Id.ToString(), diagrams);
        var (outline, _) = await Call(readOnly, "read_diagram", new { id = board.Id.ToString() });
        Assert.Contains("Nobody answers [problem]", outline);
        Assert.Contains("Calls the clinic → Nobody answers (busy hours)", outline);
        Assert.Contains(p.Name, outline);

        var (found, _) = await Call(readOnly, "search_businesses", new { query = p.Name, status = "Found" });
        Assert.Contains(p.Id.ToString(), found);
        var (details, _) = await Call(readOnly, "get_business", new { id = p.Id.ToString() });
        var business = JsonDocument.Parse(details).RootElement;
        Assert.Equal("Holon", business.GetProperty("city").GetString());
        Assert.Contains("no-shows", business.GetProperty("myNotes")[0].GetProperty("text").GetString());
        Assert.Equal("Patient journey", business.GetProperty("myDiagrams")[0].GetProperty("title").GetString());

        // Mistakes come back as a tool result the model can read
        var (badId, isError) = await Call(readOnly, "read_diagram", new { id = "not-an-id" });
        Assert.True(isError);
        Assert.Contains("not an id", badId);
        var (othersBoard, missing) = await Call(Assistant(await NewKey(viewer)), "read_diagram", new { id = board.Id.ToString() });
        Assert.True(missing);
        Assert.Contains("No diagram", othersBoard);

        // A reading key cannot write; a writing key adds to the Inbox
        var (refused, notAllowed) = await Call(readOnly, "add_note", new { text = "From Claude" });
        Assert.True(notAllowed);
        Assert.Contains("may not add notes", refused);

        var writer = Assistant(await NewKey(manager, notes: true));
        var (saved, failed) = await Call(writer, "add_note", new { text = "  Call the clinic manager on Sunday  " });
        Assert.False(failed);
        Assert.Contains("in the Inbox", saved);
        var notes = await (await manager.GetAsync("/api/notes?view=inbox")).Read<List<NoteDto>>();
        var added = Assert.Single(notes, n => n.Text == "Call the clinic manager on Sunday");
        Assert.Equal(nameof(NoteSource.Assistant), added.Source);
        Assert.True(added.InInbox);

        var (filed, _) = await Call(writer, "add_note", new { text = "Prices to check", businessId = p.Id.ToString() });
        Assert.Contains(p.Name, filed);
        var (empty, emptyError) = await Call(writer, "add_note", new { text = "   " });
        Assert.True(emptyError);
        Assert.Contains("text", empty);
    }
}
