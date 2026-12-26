using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SmartCRM.API.Controllers;
using SmartCRM.API.Services;
using SmartCRM.Core.DTOs.Projects;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.Tests;

/// <summary>Find job: CVs, what was sent to an employer, and the reminders about it.</summary>
public class VacancyApplicationTests(CrmApp app) : IClassFixture<CrmApp>
{
    private static readonly byte[] Pdf = "%PDF-1.7 test"u8.ToArray();

    private static async Task<T> Read<T>(HttpResponseMessage res)
    {
        var text = await res.Content.ReadAsStringAsync();
        Assert.True(res.IsSuccessStatusCode, text);
        return JsonSerializer.Deserialize<T>(text, FactsJson.Options)!;
    }

    private static Task<HttpResponseMessage> Upload(HttpClient c, string name, string fileName, byte[] content)
    {
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("text/html"); // what the browser says is not trusted
        return c.PostAsync("/api/vacancies/cvs", new MultipartFormDataContent { { new StringContent(name), "name" }, { file, "file", fileName } });
    }

    private static async Task<Guid> Add(HttpClient c, object facts) => (await Read<VacancyDetailsDto>(await c.PostJson("/api/vacancies", facts))).Vacancy.Id;

    [Fact]
    public async Task A_cv_is_kept_as_it_was_and_only_its_owner_sees_it()
    {
        var owner = await app.ClientFor(CrmApp.Viewer);
        var other = await app.ClientFor(CrmApp.Admin);
        var cv = await Read<JobCvDto>(await Upload(owner, " Developer, Hebrew ", "קורות חיים.pdf", Pdf));
        Assert.Equal(("Developer, Hebrew", "קורות חיים.pdf", Pdf.Length), (cv.Name, cv.FileName, cv.Size));

        var file = await owner.GetAsync($"/api/vacancies/cvs/{cv.Id}/file");
        Assert.Equal(Pdf, await file.Content.ReadAsByteArrayAsync());
        Assert.Equal(("application/pdf", "attachment"), (file.Content.Headers.ContentType!.MediaType, file.Content.Headers.ContentDisposition!.DispositionType));

        foreach (var (name, fileName, content) in new[] { ("", "a.pdf", Pdf), ("x", "a.html", Pdf), ("x", "a.pdf", "<script>"u8.ToArray()), ("x", "a.docx", Pdf), ("x", "a.pdf", Array.Empty<byte>()), ("x", "a.pdf", [.. Pdf, .. new byte[VacancyRules.MaxCvBytes]]) })
            Assert.Equal(HttpStatusCode.BadRequest, (await Upload(owner, name, fileName, content)).StatusCode);

        Assert.Empty(await Read<List<JobCvDto>>(await other.GetAsync("/api/vacancies/cvs")));
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/vacancies/cvs/{cv.Id}/file")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PutJson($"/api/vacancies/cvs/{cv.Id}", new { name = "Mine" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync($"/api/vacancies/cvs/{cv.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.CreateClient().GetAsync($"/api/vacancies/cvs/{cv.Id}/file")).StatusCode);
        var theirs = await Add(other, new { title = "Theirs" });
        Assert.Equal(HttpStatusCode.BadRequest, (await other.PutJson($"/api/vacancies/{theirs}/application", new { application = new { cvId = cv.Id } })).StatusCode);

        // The application remembers what was sent, whatever happens to the CV later
        var id = await Add(owner, new { title = "With a CV" });
        await Read<VacancyDetailsDto>(await owner.PutJson($"/api/vacancies/{id}/application", new { application = new { cvId = cv.Id }, applied = true }));
        Assert.Equal(1, (await Read<List<JobCvDto>>(await owner.GetAsync("/api/vacancies/cvs"))).Single().UsedIn);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PutJson($"/api/vacancies/cvs/{cv.Id}", new { name = "Old one" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/vacancies/cvs/{cv.Id}")).StatusCode);
        var kept = await Read<VacancyDetailsDto>(await owner.PutJson($"/api/vacancies/{id}/application", new { application = new { cvId = cv.Id, via = "AllJobs" } }));
        Assert.Equal("Developer, Hebrew", kept.Vacancy.Application.CvName);
    }

    [Fact]
    public async Task I_applied_is_written_down_with_the_day_and_an_interview_moves_it_on()
    {
        var owner = await app.ClientFor(CrmApp.Manager);
        var today = DateOnly.FromDateTime(IsraelTime.ToLocal(DateTime.UtcNow));
        var id = await Add(owner, new { title = "Developer", company = "Acme" });
        var sent = await Read<VacancyDetailsDto>(await owner.PutJson($"/api/vacancies/{id}/application", new { application = new { via = " AllJobs ", letter = "Hello", contact = "Dana" }, applied = true }));
        Assert.Equal((VacancyStatus.Applied, today, "AllJobs", null), (sent.Vacancy.Status, sent.Vacancy.Application.AppliedOn, sent.Vacancy.Application.Via, sent.Vacancy.Application.FollowUpOn));
        Assert.Equal(["New → Applied", "application: applied on, via, letter, contact"], sent.History.Take(2).Select(h => h.Text));

        var at = DateTime.Today.AddDays(5).AddHours(10);
        var invited = await Read<VacancyDetailsDto>(await owner.PutJson($"/api/vacancies/{id}/application", new { application = new { appliedOn = today, interviewAt = at.ToString("yyyy-MM-ddTHH:mm") } }));
        Assert.Equal((VacancyStatus.Interview, at), (invited.Vacancy.Status, invited.Vacancy.Application.InterviewAt));

        // From the list of statuses: the day and the reminder in a week are set by themselves
        var quick = await Add(owner, new { title = "Quick" });
        var a = (await Read<VacancyDetailsDto>(await owner.PostJson($"/api/vacancies/{quick}/status", new { status = "Applied" }))).Vacancy.Application;
        Assert.Equal((today, today.AddDays(7)), (a.AppliedOn, a.FollowUpOn));

        foreach (var bad in new object[] { new { letter = new string('a', 10_001) }, new { followUpOn = "0001-01-01" }, new { cvId = Guid.NewGuid() }, new { interviewAt = "2026-03-27T02:30" } })
            Assert.Equal(HttpStatusCode.BadRequest, (await owner.PutJson($"/api/vacancies/{id}/application", new { application = bad })).StatusCode);
        var stranger = await app.ClientFor(CrmApp.Admin);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PutJson($"/api/vacancies/{id}/application", new { application = new { } })).StatusCode);
    }

    private static readonly DateTime Now = new(2026, 12, 28, 9, 0, 0);
    private static readonly DateOnly Day = DateOnly.FromDateTime(Now);
    private static List<(string Kind, bool Late)> Due(VacancyStatus status, VacancyFacts? facts = null, VacancyApplication? application = null) =>
        VacancyReminders.For(new Vacancy { Status = status, Facts = facts ?? new() { Title = "x" }, Application = application ?? new() }, Now).Select(i => (i.Kind, i.IsOverdue)).ToList();

    [Fact]
    public void Reminders_come_on_their_day_and_stop_when_the_stage_is_over()
    {
        VacancyFacts Until(int days, bool closed = false) => new() { Title = "x", Deadline = Day.AddDays(days), Closed = closed };
        Assert.Equal([("JobDeadline", false)], Due(VacancyStatus.Considering, Until(2)));
        Assert.Equal([("JobDeadline", false)], Due(VacancyStatus.Preparing, Until(0)));
        Assert.Equal([("JobDeadline", true)], Due(VacancyStatus.Preparing, Until(-1)));
        Assert.Empty(Due(VacancyStatus.Considering, Until(3)));
        Assert.Empty(Due(VacancyStatus.Considering, Until(0, closed: true)));
        Assert.Empty(Due(VacancyStatus.New, Until(0)));
        Assert.Empty(Due(VacancyStatus.Applied, Until(0)));

        VacancyApplication Ask(int days, DateTime? interview = null) => new() { FollowUpOn = Day.AddDays(days), InterviewAt = interview };
        Assert.Equal([("JobFollowUp", false)], Due(VacancyStatus.Applied, application: Ask(0)));
        Assert.Equal([("JobFollowUp", true)], Due(VacancyStatus.Waiting, application: Ask(-1)));
        Assert.Empty(Due(VacancyStatus.Applied, application: Ask(1)));
        Assert.Empty(Due(VacancyStatus.Refused, application: Ask(-1)));

        Assert.Equal([("JobInterview", false)], Due(VacancyStatus.Interview, application: Ask(-1, Now.AddHours(26)))); // tomorrow; no asking before it
        Assert.Empty(Due(VacancyStatus.Interview, application: Ask(5, Now.AddDays(2))));
        Assert.Equal([("JobInterview", true)], Due(VacancyStatus.Interview, application: Ask(5, Now.AddHours(-1))));
        Assert.Empty(Due(VacancyStatus.Waiting, application: Ask(5, Now.AddHours(-1))));
        Assert.Equal([("JobNextStep", false)], Due(VacancyStatus.New, new() { Title = "x", NextStep = "Call", NextStepOn = Day }));
    }

    [Fact]
    public async Task Reminders_are_on_the_today_page_and_in_the_digest_of_their_owner_only()
    {
        var owner = await app.ClientFor(CrmApp.Manager);
        var title = $"Job <b>{Guid.NewGuid():N}";
        var id = await Add(owner, new { title, company = "Acme" });
        var yesterday = DateOnly.FromDateTime(IsraelTime.ToLocal(DateTime.UtcNow)).AddDays(-1);
        await Read<VacancyDetailsDto>(await owner.PutJson($"/api/vacancies/{id}/application", new { application = new { followUpOn = yesterday }, applied = true }));

        var item = Assert.Single((await (await owner.GetAsync("/api/projects/agenda")).Read<AgendaDto>()).Overdue, i => i.VacancyId == id);
        Assert.Equal(("JobFollowUp", $"{title}, Acme"), (item.Kind, item.Subtitle));
        Assert.DoesNotContain((await (await (await app.ClientFor(CrmApp.Admin)).GetAsync("/api/projects/agenda")).Read<AgendaDto>()).Overdue, i => i.VacancyId == id);

        using var scope = app.Services.CreateScope();
        var digest = scope.ServiceProvider.GetRequiredService<DigestService>();
        Assert.Contains(WebUtility.HtmlEncode(title), await digest.BuildAsync(await app.UserId(CrmApp.Manager), DateTime.UtcNow));
        Assert.DoesNotContain(WebUtility.HtmlEncode(title), await digest.BuildAsync(await app.UserId(CrmApp.Admin), DateTime.UtcNow) ?? "");
    }
}
