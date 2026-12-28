using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using SmartCRM.API.Controllers;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.Tests;

/// <summary>The user, his assistants and the developer talk topics over: messages, what is new for each, conclusions.</summary>
public class McpDiscussionTests(CrmApp app) : IClassFixture<CrmApp>
{
    private record TokenInfo(Guid Id);
    private record CreatedToken(TokenInfo Info, string Token);

    private async Task<(HttpClient Client, Guid Id)> Key(HttpClient owner, string name, bool requests = true)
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

    private static async Task<JsonElement?> Listed(HttpClient c, string id, string status = "all") =>
        (await Ok(c, "list_discussions", new { status, limit = 50 })).GetProperty("discussions").EnumerateArray()
            .Where(d => d.GetProperty("id").GetString() == id).Select(d => (JsonElement?)d).SingleOrDefault();

    private static async Task<int> New(HttpClient c, string id) => (await Listed(c, id))!.Value.GetProperty("newForYou").GetInt32();

    [Fact]
    public async Task Assistants_and_the_user_talk_and_everyone_sees_what_is_new_and_the_conclusion()
    {
        var owner = await app.ClientFor(CrmApp.Manager);
        var (gpt, gptId) = await Key(owner, "ChatGPT");
        var (developer, _) = await Key(owner, "Claude Code");
        var (muse, _) = await Key(owner, "Muse", requests: false);
        var idea = new { title = $"Цены в демо {Guid.NewGuid():N}", text = "Блок с ценами: клиент сразу спрашивает цену", place = "demo page", priority = "high" };

        var id = (await Ok(gpt, "start_discussion", idea)).GetProperty("id").GetString()!;
        // The same topic again is not started twice
        var again = await Ok(gpt, "start_discussion", idea);
        Assert.False(again.GetProperty("saved").GetBoolean());
        Assert.Equal(id, again.GetProperty("discussion").GetProperty("id").GetString());

        // New for everyone but its author, until it is read
        Assert.Equal((0, 1, 1), (await New(gpt, id), await New(developer, id), await New(muse, id)));
        Assert.True((await Ok(developer, "get_today", new { })).GetProperty("discussionsWithNewMessages").GetInt32() >= 1);
        var read = await Ok(developer, "read_discussion", new { id });
        var first = read.GetProperty("messages").EnumerateArray().Single();
        Assert.Equal(("ChatGPT", false, false, idea.text), (first.GetProperty("from").GetString(), first.GetProperty("byUser").GetBoolean(),
            first.GetProperty("mine").GetBoolean(), first.GetProperty("text").GetString()));
        Assert.Equal(1, read.GetProperty("discussion").GetProperty("newForYou").GetInt32());
        Assert.Equal(0, await New(developer, id));
        Assert.Null(await Listed(developer, id, "new"));

        // The developer answers and the user joins on the site
        await Ok(developer, "reply_to_discussion", new { id, text = "Цены лучше давать после заявки" });
        // The bell shows the topic with its first unread message, until the user reads it; another user never sees it
        async Task<NewRepliesDto?> Bell(HttpClient c) => (await (await c.GetAsync("/api/discussions/unread")).Read<List<NewRepliesDto>>()).SingleOrDefault(r => r.Id.ToString() == id);
        var waiting = await Bell(owner);
        Assert.Equal((2, "ChatGPT", idea.title, idea.text), (waiting!.Count, waiting.Author, waiting.Title, waiting.Text));
        Assert.Null(await Bell(await app.ClientFor(CrmApp.Admin)));
        var thread = await (await owner.PostAsync($"/api/discussions/{id}/read", null)).Read<DiscussionThreadDto>();
        Assert.Equal((2, 2), (thread.Messages.Count, thread.Discussion.New));
        Assert.Equal(thread.Messages[0].Id, waiting.MessageId);
        Assert.Null(await Bell(owner));
        thread = await (await owner.PostJson($"/api/discussions/{id}/messages", new { text = "Согласен с Claude" })).Read<DiscussionThreadDto>();
        Assert.Equal(0, thread.Discussion.New);
        Assert.Equal(2, await New(gpt, id));
        Assert.NotNull(await Listed(gpt, id, "new"));

        // A conclusion stands on top, by an assistant until the user confirms it; the earlier one stays among the messages
        await Ok(developer, "conclude_discussion", new { id, status = "open", summary = "Остановились на ценах после заявки" });
        await Ok(developer, "conclude_discussion", new { id, status = "declined", summary = "Цен в демо не будет" });
        var seen = (await Listed(muse, id, "declined"))!.Value;
        Assert.Equal(("Цен в демо не будет", "Claude Code", false), (seen.GetProperty("summary").GetString(), seen.GetProperty("summaryBy").GetString(), seen.GetProperty("confirmedByUser").GetBoolean()));
        thread = await (await owner.PostJson($"/api/discussions/{id}/conclude", new { status = "Declined", summary = "" })).Read<DiscussionThreadDto>();
        Assert.Equal((true, "Цен в демо не будет"), (thread.Discussion.Confirmed, thread.Discussion.Summary));
        var messages = (await Ok(gpt, "read_discussion", new { id })).GetProperty("messages").EnumerateArray().ToList();
        Assert.Contains(messages, m => m.GetProperty("text").GetString() == "Остановились на ценах после заявки" && m.GetProperty("conclusion").GetString() == "open");
        Assert.True(messages.Single(m => m.GetProperty("text").GetString() == "Согласен с Claude").GetProperty("byUser").GetBoolean());
        Assert.True((await Listed(gpt, id))!.Value.GetProperty("confirmedByUser").GetBoolean());

        // Only the last messages, and how many were left out
        var last = await Ok(gpt, "read_discussion", new { id, limit = 1 });
        Assert.Equal((1, messages.Count - 1), (last.GetProperty("messages").GetArrayLength(), last.GetProperty("earlierMessagesNotShown").GetInt32()));

        // The user reopens it; an assistant changing it again takes the confirmation away
        thread = await (await owner.PostJson($"/api/discussions/{id}/conclude", new { status = "Open" })).Read<DiscussionThreadDto>();
        Assert.Equal((DiscussionStatus.Open, true), (thread.Discussion.Status, thread.Discussion.Confirmed));
        await Ok(gpt, "conclude_discussion", new { id, status = "decided", summary = "Сделать" });
        Assert.False((await Listed(developer, id))!.Value.GetProperty("confirmedByUser").GetBoolean());

        // Reconnecting an assistant removes its old key, not what it wrote
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/tokens/{gptId}")).StatusCode);
        Assert.Contains((await Ok(developer, "read_discussion", new { id })).GetProperty("messages").EnumerateArray(), m => m.GetProperty("from").GetString() == "ChatGPT");
    }

    [Fact]
    public async Task Writing_needs_the_right_and_everything_stays_with_its_owner()
    {
        var owner = await app.ClientFor(CrmApp.Manager);
        var other = await app.ClientFor(CrmApp.Admin);
        var (reader, _) = await Key(owner, "Reader", requests: false);
        var (gpt, _) = await Key(owner, "ChatGPT");
        var (stranger, _) = await Key(other, "Muse");
        var title = $"Idea {Guid.NewGuid():N}";
        Assert.Contains("may not", await Fails(reader, "start_discussion", new { title, text = "x" }));
        Assert.Contains("Give text", await Fails(gpt, "start_discussion", new { title }));
        Assert.Contains("150", await Fails(gpt, "start_discussion", new { title = new string('a', 151), text = "x" }));
        Assert.Contains("priority", await Fails(gpt, "start_discussion", new { title, text = "x", priority = "now" }));

        // The user starts one himself
        var id = (await (await owner.PostJson("/api/discussions", new { title, text = "x" })).Read<DiscussionThreadDto>()).Discussion.Id.ToString();
        Assert.Equal(1, await New(gpt, id));
        Assert.Contains("may not", await Fails(reader, "reply_to_discussion", new { id, text = "y" }));
        Assert.Contains("may not", await Fails(reader, "conclude_discussion", new { id, status = "done", summary = "y" }));
        Assert.Contains("Give summary", await Fails(gpt, "conclude_discussion", new { id, status = "done" }));
        Assert.Contains("status must be", await Fails(gpt, "conclude_discussion", new { id, status = "later", summary = "y" }));
        Assert.Contains("status must be", await Fails(gpt, "list_discussions", new { status = "later" }));

        // An admin sees nothing of it either
        Assert.Null(await Listed(stranger, id));
        foreach (var tool in new[] { "read_discussion", "reply_to_discussion", "conclude_discussion" })
            Assert.Contains("No discussion", await Fails(stranger, tool, new { id, text = "y", status = "done", summary = "y" }));
        Assert.DoesNotContain(await (await other.GetAsync("/api/discussions")).Read<List<DiscussionDto>>(), d => d.Id.ToString() == id);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync($"/api/discussions/{id}/read", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostJson($"/api/discussions/{id}/messages", new { text = "y" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostJson($"/api/discussions/{id}/conclude", new { status = "Done" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync($"/api/discussions/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.CreateClient().GetAsync("/api/discussions")).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostJson("/api/discussions", new { title, text = " " })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostJson($"/api/discussions/{id}/conclude", new { status = "Done", summary = new string('a', 2001) })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/discussions/{id}")).StatusCode);
        Assert.Null(await Listed(gpt, id));
    }

    [Fact]
    public async Task A_button_asks_models_which_answer_in_the_topic_once_each()
    {
        var owner = await app.ClientFor(CrmApp.Viewer);
        var (gpt, _) = await Key(owner, "ChatGPT");
        var title = $"Кнопка {Guid.NewGuid():N}";
        var id = (await (await owner.PostJson("/api/discussions", new { title, text = "Нужна ли ночная тема?" })).Read<DiscussionThreadDto>()).Discussion.Id.ToString();
        await Ok(gpt, "reply_to_discussion", new { id, text = "Да, нужна" });
        Task<HttpResponseMessage> Ask(HttpClient c, params string[] providers) => c.PostJson($"/api/discussions/{id}/opinions", new { providers });

        var advisers = await (await owner.GetAsync("/api/discussions/advisers")).Read<AdvisersDto>();
        Assert.Equal(["Groq", "Gemini"], advisers.Advisers.Select(a => a.Name));
        Assert.Equal(DiscussionAdvisers.DailyLimit, advisers.Left);

        app.Gemini.ChatReply = " Сначала палитра. ";
        try
        {
            // Both at once, each without the other's answer, and nobody else answers after them
            var (groqBefore, geminiBefore) = (app.Analyzer.Chats.Count, app.Gemini.Chats.Count);
            var both = await (await Ask(owner, "groq", "gemini")).Read<OpinionsDto>();
            Assert.Empty(both.Failed);
            Assert.Equal(["Groq", "Gemini"], both.Thread.Messages.Skip(2).Select(m => m.Author));
            Assert.Equal((false, "Сначала палитра."), (both.Thread.Messages[3].ByUser, both.Thread.Messages[3].Text));
            Assert.Equal((groqBefore + 1, geminiBefore + 1), (app.Analyzer.Chats.Count, app.Gemini.Chats.Count));
            var context = app.Gemini.Chats[^1].Turns.Single().Text;
            Assert.Contains(title, context);
            Assert.Contains("[the user]\nНужна ли ночная тема?", context);
            Assert.Contains("[ChatGPT]\nДа, нужна", context);
            Assert.DoesNotContain("[Groq]", context);

            // New on the bell, new for the other assistants
            var bell = (await (await owner.GetAsync("/api/discussions/unread")).Read<List<NewRepliesDto>>()).Single(r => r.Id.ToString() == id);
            Assert.Equal(3, bell.Count);
            Assert.Equal(3, await New(gpt, id));

            // One fails, the other's answer stays
            app.Analyzer.Failure = "could not reach Groq, try again";
            var one = await (await Ask(owner, "groq", "gemini")).Read<OpinionsDto>();
            Assert.Equal(new NoOpinionDto("Groq", "could not reach Groq, try again"), one.Failed.Single());
            Assert.Equal(5, one.Thread.Messages.Count);

            Assert.Equal(HttpStatusCode.BadRequest, (await Ask(owner)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await Ask(owner, "openai")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await Ask(await app.ClientFor(CrmApp.Admin), "gemini")).StatusCode);

            // A second press while the first is running
            var userId = await UserId(CrmApp.Viewer);
            Assert.True(DiscussionAdvisers.Begin(userId));
            Assert.Equal(HttpStatusCode.Conflict, (await Ask(owner, "gemini")).StatusCode);
            DiscussionAdvisers.Finish(userId);

            // The day's limit: 3 answers are used, 2 at once do not fit into the last one
            using (var scope = app.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var d = await db.Discussions.SingleAsync(x => x.Id == Guid.Parse(id));
                for (var i = 0; i < DiscussionAdvisers.DailyLimit - 4; i++) db.DiscussionMessages.Add(d.Say("Gemini", "x"));
                await db.SaveChangesAsync();
            }
            Assert.Equal(1, (await (await owner.GetAsync("/api/discussions/advisers")).Read<AdvisersDto>()).Left);
            Assert.Equal(HttpStatusCode.BadRequest, (await Ask(owner, "groq", "gemini")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await Ask(owner, "gemini")).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await Ask(owner, "gemini")).StatusCode);
        }
        finally
        {
            app.Gemini.ChatReply = null;
            app.Analyzer.Failure = null;
        }
    }

    [Fact]
    public void A_long_topic_is_cut_to_its_latest_messages()
    {
        var d = new Discussion { Title = "Long", Summary = "So far", SummaryBy = "Muse" };
        var messages = Enumerable.Range(0, 30).Select(i => d.Say("Muse", $"m{i} " + new string('a', 4990))).ToList();
        var context = DiscussionAdvisers.Context(d, messages);
        Assert.InRange(context.Length, 5000, DiscussionAdvisers.MaxContext + 100);
        Assert.Contains("m29 ", context);
        Assert.DoesNotContain("m0 ", context);
        Assert.Contains("earlier messages are not shown", context);
        Assert.Contains("the user has not confirmed it): So far", context);
    }

    private async Task<string> UserId(string email)
    {
        using var scope = app.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync();
    }

    [Fact]
    public async Task Old_requests_for_the_developer_become_discussions()
    {
        // A database of its own, brought to the version before discussions
        using var scope = app.Services.CreateScope();
        var cs = new Npgsql.NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")) { Database = $"smartcrm_test_{Guid.NewGuid():N}" };
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(cs.ConnectionString).Options);
        try
        {
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync("DevRequests");
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO "Users" ("Id", "FullName", "CreatedAt", "IsActive", "EmailConfirmed", "PhoneNumberConfirmed", "TwoFactorEnabled", "LockoutEnabled", "AccessFailedCount")
                VALUES ('u', 'User', now(), TRUE, TRUE, FALSE, FALSE, FALSE, 0);
                INSERT INTO "DevRequests" ("Id", "UserId", "AuthorName", "Title", "What", "Why", "Priority", "Status", "Answer", "CreatedAt", "AnsweredAt") VALUES
                (gen_random_uuid(), 'u', 'ChatGPT', 'new', 'what', 'why', 'High', 'New', NULL, now() - interval '1 hour', NULL),
                (gen_random_uuid(), 'u', 'ChatGPT', 'accepted', 'what', 'why', 'Normal', 'Accepted', NULL, now() - interval '1 hour', now()),
                (gen_random_uuid(), 'u', 'ChatGPT', 'done', 'what', 'why', 'Low', 'Done', 'answer', now() - interval '1 hour', now());
                """);
            await migrator.MigrateAsync();

            var all = await db.Discussions.AsNoTracking().Include(d => d.Messages).ToDictionaryAsync(d => d.Title);
            Assert.Equal((DiscussionStatus.Open, DiscussionPriority.High, 1), (all["new"].Status, all["new"].Priority, all["new"].Messages.Count));
            Assert.Equal(("ChatGPT", "what\n\nWhy: why"), (all["new"].Messages[0].AuthorName, all["new"].Messages[0].Text));
            Assert.Equal((DiscussionStatus.Decided, 2), (all["accepted"].Status, all["accepted"].Messages.Count));
            Assert.Equal((DiscussionStatus.Done, "answer"), (all["done"].Status, all["done"].Summary));
            Assert.Equal(DiscussionStatus.Done, all["done"].Messages.MaxBy(m => m.CreatedAt)!.Conclusion);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }
}
