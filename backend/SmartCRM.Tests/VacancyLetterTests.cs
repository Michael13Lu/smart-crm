using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using SmartCRM.API.Controllers;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.Tests;

/// <summary>Find job: assistants read a CV the user opened to them and leave a draft of the cover letter.</summary>
public class VacancyLetterTests(CrmApp app) : IClassFixture<CrmApp>
{
    private record CreatedToken(string Token);

    private static async Task<T> Read<T>(HttpResponseMessage res)
    {
        var text = await res.Content.ReadAsStringAsync();
        Assert.True(res.IsSuccessStatusCode, text);
        return JsonSerializer.Deserialize<T>(text, FactsJson.Options)!;
    }

    private async Task<HttpClient> Key(HttpClient owner, string name, bool jobs = true)
    {
        var made = await (await owner.PostJson("/api/tokens", new { name, rights = new { jobs } })).Read<CreatedToken>();
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", made.Token);
        return client;
    }

    private static async Task<(string Text, bool Failed)> Call(HttpClient c, string tool, object arguments)
    {
        var message = JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name = tool, arguments } });
        var res = await c.PostAsync("/mcp", new StringContent(message, Encoding.UTF8, "application/json"));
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

    private static byte[] Docx(string body)
    {
        using var file = new MemoryStream();
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
        using (var w = new StreamWriter(zip.CreateEntry("word/document.xml").Open()))
            w.Write($"<?xml version=\"1.0\"?><w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>{body}</w:body></w:document>");
        return file.ToArray();
    }
    private static async Task<Guid> Upload(HttpClient c, string name, string fileName, byte[] content) =>
        (await Read<JobCvDto>(await c.PostAsync("/api/vacancies/cvs", new MultipartFormDataContent { { new StringContent(name), "name" }, { new ByteArrayContent(content), "file", fileName } }))).Id;

    [Fact]
    public void The_text_of_a_word_file_is_read_and_contacts_are_hidden()
    {
        static string? Of(byte[] content, string name = "cv.docx") => CvText.Of(new JobCv { FileName = name, Content = content });
        Assert.Equal("מפתח Full Stack\nC# .NET", Of(Docx("<w:p><w:r><w:t>מפתח </w:t></w:r><w:r><w:t>Full Stack</w:t></w:r></w:p><w:p/><w:p><w:r><w:t>C#</w:t><w:tab/><w:t>.NET</w:t></w:r></w:p>")));
        Assert.Null(Of(Docx("")));
        Assert.Null(Of("PK\x03\x04 broken"u8.ToArray()));
        Assert.Null(Of(Docx("<w:p>")));
        Assert.Null(Of("%PDF-1.7"u8.ToArray(), "cv.pdf"));
        Assert.Equal("Tel: [phone hidden], [phone hidden], [email hidden]. 2015-2017, 2018–2026, 150 000 users",
            CvText.ForAssistants("Tel: 050-123-4567, +972 50 1234567, a.b@mail.co.il. 2015-2017, 2018–2026, 150 000 users"));
    }

    [Fact]
    public async Task An_assistant_reads_only_an_opened_cv_and_leaves_a_draft_letter()
    {
        var owner = await app.ClientFor(CrmApp.Manager);
        var gpt = await Key(owner, "ChatGPT");
        var reader = await Key(owner, "Reader", jobs: false);
        var stranger = await Key(await app.ClientFor(CrmApp.Viewer), "Muse");
        var word = await Upload(owner, "Developer", "cv.docx", Docx("<w:p><w:r><w:t>C# developer, 0501234567</w:t></w:r></w:p>"));
        var pdf = await Upload(owner, "Support", "cv.pdf", "%PDF-1.7"u8.ToArray());

        var none = await Ok(gpt, "list_cvs", new { });
        Assert.Equal(0, none.GetProperty("count").GetInt32());
        Assert.StartsWith("2 more", none.GetProperty("note").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PutJson($"/api/vacancies/cvs/{word}", new { forAssistants = true })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PutJson($"/api/vacancies/cvs/{pdf}", new { forAssistants = true })).StatusCode); // nothing to read
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PutJson($"/api/vacancies/cvs/{pdf}", new { text = "Helps clients", forAssistants = true })).StatusCode);
        Assert.Equal("Helps clients", (await Read<CvTextDto>(await owner.GetAsync($"/api/vacancies/cvs/{pdf}/text"))).Text);
        Assert.Equal(HttpStatusCode.NotFound, (await (await app.ClientFor(CrmApp.Admin)).GetAsync($"/api/vacancies/cvs/{pdf}/text")).StatusCode);
        Assert.Equal(["Helps clients", "C# developer, [phone hidden]"], (await Ok(gpt, "list_cvs", new { })).GetProperty("cvs").EnumerateArray().Select(x => x.GetProperty("text").GetString()));
        Assert.Equal(0, (await Ok(stranger, "list_cvs", new { })).GetProperty("count").GetInt32());

        var id = (await Read<VacancyDetailsDto>(await owner.PostJson("/api/vacancies", new { title = "Developer", company = "Acme" }))).Vacancy.Id;
        Assert.Contains("may not", await Fails(reader, "save_application", new { id, letter = "Hi" }));
        Assert.Contains("No vacancy", await Fails(stranger, "save_application", new { id, letter = "Hi" }));
        Assert.Contains("letterBy", await Fails(gpt, "save_application", new { id, letter = "Hi", letterBy = "User" }));
        Assert.Contains("wrong name", await Fails(gpt, "save_application", new { id, salary = 5 }));

        await Ok(gpt, "save_application", new { id, letter = "First draft", cvId = word });
        async Task<VacancyDetailsDto> Now() => await Read<VacancyDetailsDto>(await owner.GetAsync($"/api/vacancies/{id}"));
        var v = (await Now()).Vacancy;
        Assert.Equal((VacancyStatus.New, "First draft", "ChatGPT", "Developer", null), (v.Status, v.Application.Letter, v.Application.LetterBy, v.Application.CvName, v.Application.AppliedOn));

        // The user's own wording is his; it is replaced only when he asked, and stays in the history
        var edited = await Read<VacancyDetailsDto>(await owner.PutJson($"/api/vacancies/{id}/application", new { application = v.Application with { Letter = "My words" } }));
        Assert.Null(edited.Vacancy.Application.LetterBy);
        Assert.Contains("already there", await Fails(gpt, "save_application", new { id, letter = "Second draft" }));
        await Ok(gpt, "save_application", new { id, letter = "Second draft", replaceLetter = true });
        Assert.Contains((await Now()).History, h => h.Text.EndsWith("My words") && !h.ByUser);

        // What the user told the assistant in the chat
        var sent = await Ok(gpt, "save_application", new { id, applied = true, via = "AllJobs" });
        Assert.Equal("Applied", sent.GetProperty("status").GetString());
        v = (await Now()).Vacancy;
        Assert.NotNull(v.Application.AppliedOn);
        Assert.Contains("already sent", await Fails(gpt, "save_application", new { id, letter = "Third", replaceLetter = true }));
        Assert.False((await Ok(gpt, "save_application", new { id, via = "AllJobs" })).GetProperty("saved").GetBoolean());
    }
}
