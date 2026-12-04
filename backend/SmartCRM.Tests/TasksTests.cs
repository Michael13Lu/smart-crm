using System.Net;

namespace SmartCRM.Tests;

public class TasksTests(CrmApp app) : IClassFixture<CrmApp>
{
    private async Task<(HttpClient client, ProjectView order)> NewOrder()
    {
        var client = await app.ClientFor(CrmApp.Manager);
        var res = await client.PostJson("/api/projects", new { title = $"Order {Guid.NewGuid():N}", status = "InProgress" });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (client, await res.Read<ProjectView>());
    }

    [Fact]
    public async Task A_task_can_be_attached_to_an_order_and_listed_by_it()
    {
        var (client, order) = await NewOrder();
        var res = await client.PostJson("/api/tasks", new
        {
            title = "Send the invoice",
            priority = "High",
            dueDate = DateTime.UtcNow.AddDays(-1),
            relatedProjectId = order.Id,
        });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var task = await res.Read<TaskView>();
        Assert.Equal(order.Id, task.RelatedProject?.Id);
        Assert.Equal(order.Title, task.RelatedProject?.Name);

        var byOrder = await (await client.GetAsync($"/api/tasks?projectId={order.Id}")).Read<List<TaskView>>();
        Assert.Equal(task.Id, Assert.Single(byOrder).Id);

        // On Today the overdue task points at its order.
        var agenda = await (await client.GetAsync("/api/projects/agenda")).Read<AgendaView>();
        Assert.Contains(agenda.Overdue, i => i.Kind == "Task" && i.ProjectId == order.Id);
    }

    [Fact]
    public async Task A_task_can_be_moved_off_an_order()
    {
        var (client, order) = await NewOrder();
        var task = await (await client.PostJson("/api/tasks", new { title = "Check DNS", priority = "Low", relatedProjectId = order.Id })).Read<TaskView>();

        var cleared = await (await client.PutJson($"/api/tasks/{task.Id}", new { clearProject = true })).Read<TaskView>();
        Assert.Null(cleared.RelatedProject);
    }

    [Fact]
    public async Task Deleting_the_order_keeps_its_tasks_without_the_link()
    {
        var (client, order) = await NewOrder();
        var task = await (await client.PostJson("/api/tasks", new { title = "Back up the DB", priority = "Medium", relatedProjectId = order.Id })).Read<TaskView>();

        var admin = await app.ClientFor(CrmApp.Admin);
        Assert.True((await admin.DeleteAsync($"/api/projects/{order.Id}")).IsSuccessStatusCode);

        var after = await (await client.GetAsync($"/api/tasks/{task.Id}")).Read<TaskView>();
        Assert.Null(after.RelatedProject);
    }

    [Fact]
    public async Task An_unknown_order_is_rejected()
    {
        var client = await app.ClientFor(CrmApp.Manager);
        var res = await client.PostJson("/api/tasks", new { title = "Ghost", priority = "Low", relatedProjectId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Viewers_cannot_create_tasks()
    {
        var viewer = await app.ClientFor(CrmApp.Viewer);
        var res = await viewer.PostJson("/api/tasks", new { title = "Nope", priority = "Low" });
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }
}
