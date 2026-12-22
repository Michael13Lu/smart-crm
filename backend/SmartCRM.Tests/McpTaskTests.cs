using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace SmartCRM.Tests;

/// <summary>The MCP tools for tasks and the day: list_tasks, add_task, complete_task and get_today.</summary>
public class McpTaskTests(CrmApp app) : IClassFixture<CrmApp>
{
    private record CreatedToken(string Token);
    private record Related(Guid Id, string Name);
    private record TaskApiView(Guid Id, string Title, string Status, Related? RelatedProspect);
    private record ActionDto(string KeyName, string Tool, Guid? ObjectId);

    private static string Unique(string s) => $"{s} {Guid.NewGuid():N}"[..(s.Length + 9)];

    private async Task<HttpClient> Key(HttpClient owner, bool tasks, bool businesses = false, string name = "Muse")
    {
        var res = await owner.PostJson("/api/tokens", new { name, rights = new { notes = false, businesses, tasks } });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await res.Read<CreatedToken>()).Token);
        return client;
    }

    private static async Task<(JsonElement Json, string Text, bool IsError)> Call(HttpClient c, string tool, object? arguments = null)
    {
        var message = JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name = tool, arguments = arguments ?? new { } } });
        var res = await c.PostAsync("/mcp", new StringContent(message, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var result = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement.GetProperty("result").Clone();
        var text = result.GetProperty("content")[0].GetProperty("text").GetString()!;
        var isError = result.GetProperty("isError").GetBoolean();
        return (isError ? default : JsonDocument.Parse(text).RootElement.Clone(), text, isError);
    }

    private static List<JsonElement> Items(JsonElement e, string name) => e.GetProperty(name).EnumerateArray().ToList();
    private static Guid Id(JsonElement e) => Guid.Parse(e.GetProperty("id").GetString()!);

    [Fact]
    public async Task An_assistant_adds_lists_and_completes_tasks_about_a_business()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var muse = await Key(manager, tasks: true, businesses: true);
        var (business, _, _) = await Call(muse, "add_business", new { name = Unique("Task clinic") });
        var businessId = Id(business);
        var title = Unique("Call the clinic manager");

        var (added, text, failed) = await Call(muse, "add_task", new
        {
            title, businessId = businessId.ToString(), dueAt = DateTime.UtcNow.AddHours(-2).ToString("o"), priority = "high",
            note = "Ask about no-shows", idempotencyKey = "task-" + title,
        });
        Assert.False(failed, text);
        Assert.True(added.GetProperty("overdue").GetBoolean());
        Assert.Equal("open", added.GetProperty("status").GetString());
        var taskId = Id(added);

        // The same call again adds nothing
        var (again, _, _) = await Call(muse, "add_task", new { title, idempotencyKey = "task-" + title });
        Assert.Equal(taskId, Id(again));

        // The Tasks page shows it with its business
        var tasks = await (await manager.GetAsync("/api/tasks")).Read<List<TaskApiView>>();
        var onPage = Assert.Single(tasks, t => t.Title == title);
        Assert.Equal(businessId, onPage.RelatedProspect?.Id);

        var (forBusiness, _, _) = await Call(muse, "list_tasks", new { businessId = businessId.ToString() });
        var listed = Assert.Single(Items(forBusiness, "tasks"));
        Assert.Equal(business.GetProperty("name").GetString(), listed.GetProperty("business").GetString());
        Assert.Equal("high", listed.GetProperty("priority").GetString());
        var (due, _, _) = await Call(muse, "list_tasks", new { dueBefore = DateTime.UtcNow.ToString("o"), query = title[..20] });
        Assert.Contains(Items(due, "tasks"), t => Id(t) == taskId);

        // Done, and done again changes nothing
        var (done, _, _) = await Call(muse, "complete_task", new { id = taskId.ToString() });
        Assert.Equal("done", done.GetProperty("status").GetString());
        Assert.False(done.GetProperty("overdue").GetBoolean());
        var (doneAgain, _, againError) = await Call(muse, "complete_task", new { id = taskId.ToString() });
        Assert.False(againError);
        Assert.Equal("done", doneAgain.GetProperty("status").GetString());
        var actions = await (await manager.GetAsync("/api/tokens/actions?limit=200")).Read<List<ActionDto>>();
        Assert.Single(actions, a => a.Tool == "complete_task" && a.ObjectId == taskId);
        Assert.Single(actions, a => a.Tool == "add_task" && a.ObjectId == taskId);

        var (open, _, _) = await Call(muse, "list_tasks", new { businessId = businessId.ToString() });
        Assert.Empty(Items(open, "tasks"));
        var (closed, _, _) = await Call(muse, "list_tasks", new { businessId = businessId.ToString(), status = "done" });
        Assert.Single(Items(closed, "tasks"));

        var (_, noTitle, noTitleError) = await Call(muse, "add_task", new { title = " " });
        Assert.True(noTitleError);
        Assert.Contains("title", noTitle);
        var (_, missing, missingError) = await Call(muse, "complete_task", new { id = Guid.NewGuid().ToString() });
        Assert.True(missingError);
        Assert.Contains("No task", missing);
    }

    [Fact]
    public async Task Tasks_of_another_users_order_stay_hidden_and_a_key_without_the_right_changes_nothing()
    {
        var admin = await app.ClientFor(CrmApp.Admin);
        var manager = await app.ClientFor(CrmApp.Manager);
        var order = await (await admin.PostJson("/api/projects", new { title = Unique("Admin order"), currency = "USD", status = "Found" })).Read<ProjectView>();
        var hidden = await (await admin.PostJson("/api/tasks", new { title = Unique("Admin's own"), priority = "Low", relatedProjectId = order.Id })).Read<TaskView>();

        var reader = await Key(manager, tasks: false);
        var (all, _, _) = await Call(reader, "list_tasks", new { status = "all", limit = 50, query = "Admin's own" });
        Assert.DoesNotContain(Items(all, "tasks"), t => Id(t) == hidden.Id);
        var (_, refused, refusedError) = await Call(reader, "add_task", new { title = "Nope" });
        Assert.True(refusedError);
        Assert.Contains("may not add or complete tasks", refused);

        var writer = await Key(manager, tasks: true);
        var (_, notYours, notYoursError) = await Call(writer, "complete_task", new { id = hidden.Id.ToString() });
        Assert.True(notYoursError);
        Assert.Contains("No task", notYours);
    }

    [Fact]
    public async Task Get_today_gathers_the_day_in_one_call()
    {
        var manager = await app.ClientFor(CrmApp.Manager);
        var muse = await Key(manager, tasks: true, businesses: true);
        var (late, _, _) = await Call(muse, "add_business", new { name = Unique("Late follow-up"), nextContactAt = DateTime.UtcNow.AddDays(-1).ToString("o") });
        var (answered, _, _) = await Call(muse, "add_business", new { name = Unique("Answered") });
        await Call(muse, "record_contact", new { businessId = Id(answered).ToString(), channel = "whatsapp", direction = "in", summary = "Wants prices", outcome = "interested" });
        var title = Unique("Overdue task");
        var (task, _, _) = await Call(muse, "add_task", new { title, dueAt = DateTime.UtcNow.AddDays(-1).ToString("o") });
        await manager.PostJson("/api/notes", new { text = "Inbox thought " + Guid.NewGuid() });

        var reader = await Key(manager, tasks: false);
        var (today, text, failed) = await Call(reader, "get_today");
        Assert.False(failed, text);
        Assert.Equal("Asia/Jerusalem", today.GetProperty("timeZone").GetString());
        Assert.Contains(Items(today, "overdue"), i => i.GetProperty("taskId").GetString() == Id(task).ToString());
        var (aboutLate, _, _) = await Call(muse, "add_task", new { title = Unique("Write to them"), businessId = Id(late).ToString(), dueAt = DateTime.UtcNow.AddMinutes(-5).ToString("o") });
        var (withBusiness, _, _) = await Call(reader, "get_today");
        var item = Assert.Single(Items(withBusiness, "overdue"), i => i.GetProperty("taskId").GetString() == Id(aboutLate).ToString());
        Assert.Equal(late.GetProperty("name").GetString(), item.GetProperty("about").GetString());
        var follow = Assert.Single(Items(today, "followUpBusinesses"), b => Id(b) == Id(late));
        Assert.True(follow.GetProperty("overdue").GetBoolean());
        var answer = Assert.Single(Items(today, "recentAnswers"), a => a.GetProperty("businessId").GetString() == Id(answered).ToString());
        Assert.Contains("Wants prices", answer.GetProperty("text").GetString());
        Assert.True(today.GetProperty("inboxNotes").GetInt32() >= 1);
        foreach (var part in new[] { "dueToday", "meetingsToday", "ordersAwaitingReply", "ordersAwaitingPayment" })
            Assert.Equal(JsonValueKind.Array, today.GetProperty(part).ValueKind);
    }
}
