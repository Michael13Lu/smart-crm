using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;
using TaskStatus = SmartCRM.Core.Entities.TaskStatus;

namespace SmartCRM.API.Controllers;

/// <summary>
/// The MCP tools for tasks and the day: list tasks, add one, mark one done, and the morning summary (get_today)
/// with what is overdue, what is due today, who to follow up, meetings, fresh answers from businesses and orders waiting.
/// The user sees the same tasks as on the Tasks page: everything except tasks tied to another user's order.
/// </summary>
public partial class McpController
{
    public const int MaxTaskTitle = 300;
    public const int MaxTaskNote = 2000;
    /// <summary>How far back get_today looks for answers from businesses.</summary>
    public const int RecentAnswersHours = 48;

    private static IEnumerable<JsonObject> TaskTools() =>
    [
        Tool("list_tasks", "List tasks",
            "The user's tasks: open ones by due date (overdue first), or done ones newest first. Each says whether it is overdue " +
            "and which business or order it is about.",
            readOnly: true,
            ("status", Choice("open (default), done or all.", "open", "done", "all"), false),
            ("dueBefore", Text("Only tasks due before this ISO 8601 time."), false),
            ("businessId", Text("Only tasks about this business."), false),
            ("query", Text("Words in the title."), false),
            ("limit", Number($"How many, 1–{MaxListed} (default 20)."), false)),
        Tool("add_task", "Add a task",
            "Adds a task for the user, e.g. \"Call the clinic manager\" due on Sunday about a business. Needs a key that may write tasks.",
            readOnly: false,
            ("title", Text($"What to do, up to {MaxTaskTitle} characters."), true),
            ("dueAt", Text("When it is due, ISO 8601."), false),
            ("businessId", Text("The business it is about (id from search_businesses)."), false),
            ("priority", Choice("low, medium (default) or high.", "low", "medium", "high"), false),
            ("note", Text($"Details, up to {MaxTaskNote} characters."), false),
            ("idempotencyKey", Text("Any unique string: calling again with the same key returns the first answer instead of adding twice."), false)),
        Tool("complete_task", "Complete a task",
            "Marks a task done. Calling it again on a done task changes nothing. Needs a key that may write tasks.",
            readOnly: false,
            ("id", Text("The task's id from list_tasks or get_today."), true)),
        Tool("get_today", "Today",
            "The user's day in one call (Israel time): overdue and today's tasks and order reminders, businesses to follow up, " +
            $"today's meetings, answers from businesses in the last {RecentAnswersHours} hours, orders waiting for a reply or a payment, " +
            "and how many notes wait in the Inbox. Read it first thing in the morning.",
            readOnly: true),
    ];

    // ── list_tasks ────────────────────────────────────────────────

    /// <summary>Tasks the user sees: all but those tied to another user's order.</summary>
    private IQueryable<TaskItem> VisibleTasks(Caller c) =>
        db.Tasks.Where(t => t.RelatedProjectId == null || t.RelatedProject!.OwnerId == c.UserId);

    private async Task<object> ListTasks(Caller c, JsonObject a, CancellationToken ct)
    {
        var query = VisibleTasks(c).AsNoTracking();
        var status = OneOf(a, "status", "open", "done", "all") ?? "open";
        query = status switch
        {
            "open" => query.Where(t => t.Status != TaskStatus.Done),
            "done" => query.Where(t => t.Status == TaskStatus.Done),
            _ => query,
        };
        if (DateArg(a, "dueBefore") is { } due) query = query.Where(t => t.DueDate != null && t.DueDate <= due);
        if (GuidArg(a, "businessId") is { } pid) query = query.Where(t => t.RelatedProspectId == pid);
        if (Str(a, "query") is { } words) query = query.Where(t => t.Title.ToLower().Contains(words.ToLower()));
        query = status == "done"
            ? query.OrderByDescending(t => t.UpdatedAt)
            : query.OrderBy(t => t.DueDate == null).ThenBy(t => t.DueDate).ThenByDescending(t => t.Priority);

        var tasks = await query.Take(Limit(a)).Select(TaskRow).ToListAsync(ct);
        var now = DateTime.UtcNow;
        return new { count = tasks.Count, tasks = tasks.Select(t => TaskOut(t, now)) };
    }

    private sealed record TaskData(
        Guid Id, string Title, string? Description, TaskStatus Status, TaskPriority Priority, DateTime? DueDate,
        Guid? BusinessId, string? Business, Guid? OrderId, string? Order, DateTime UpdatedAt);

    private static readonly System.Linq.Expressions.Expression<Func<TaskItem, TaskData>> TaskRow = t => new TaskData(
        t.Id, t.Title, t.Description, t.Status, t.Priority, t.DueDate,
        t.RelatedProspectId, t.RelatedProspect != null ? t.RelatedProspect.Name : null,
        t.RelatedProjectId, t.RelatedProject != null ? t.RelatedProject.Title : null, t.UpdatedAt);

    private static object TaskOut(TaskData t, DateTime now) => new
    {
        id = t.Id,
        title = t.Title,
        note = t.Description is null ? null : t.Description.Length <= 500 ? t.Description : t.Description[..500] + "…(cut)",
        status = t.Status == TaskStatus.Done ? "done" : "open",
        priority = t.Priority.ToString().ToLowerInvariant(),
        dueAt = t.DueDate,
        overdue = t.Status != TaskStatus.Done && t.DueDate < now,
        businessId = t.BusinessId,
        business = t.Business,
        orderId = t.OrderId,
        order = t.Order,
        completedAt = t.Status == TaskStatus.Done ? t.UpdatedAt : (DateTime?)null,
    };

    private async Task<object> OneTask(Caller c, Guid id, CancellationToken ct) =>
        TaskOut(await VisibleTasks(c).AsNoTracking().Where(t => t.Id == id).Select(TaskRow).FirstAsync(ct), DateTime.UtcNow);

    // ── add_task / complete_task ──────────────────────────────────

    private async Task<object> AddTask(Caller c, JsonObject a, CancellationToken ct)
    {
        Require(c.Tasks, "add or complete tasks");
        RequireEditor(c, "add tasks");
        var title = Str(a, "title") ?? throw new ToolProblem("Give the task's title: what to do.");
        if (title.Length > MaxTaskTitle) throw new ToolProblem($"The title can be up to {MaxTaskTitle} characters.");
        var note = Str(a, "note");
        if (note is { Length: > MaxTaskNote }) throw new ToolProblem($"The note can be up to {MaxTaskNote} characters.");
        var due = DateArg(a, "dueAt");
        var priority = (OneOf(a, "priority", "low", "medium", "high") ?? "medium") switch
        {
            "low" => TaskPriority.Low, "high" => TaskPriority.High, _ => TaskPriority.Medium,
        };
        var idem = Str(a, "idempotencyKey");
        if (idem is { Length: > 100 }) throw new ToolProblem("idempotencyKey can be up to 100 characters.");
        if ((await IdempotentAnswers(c, "add_task", [idem], ct)).TryGetValue(idem ?? "", out var earlier)) return earlier;

        Guid? businessId = null;
        string? business = null;
        if (GuidArg(a, "businessId") is { } pid)
        {
            var p = await db.Prospects.AsNoTracking().Where(x => x.Id == pid).Select(x => new { x.Id, x.Name, x.LeadId }).FirstOrDefaultAsync(ct)
                    ?? throw new ToolProblem("No business with that id: look it up with search_businesses.");
            (businessId, business) = (p.Id, p.Name);
        }
        await CheckDailyLimit(c, 1, ct);

        var task = new TaskItem
        {
            Title = title, Description = note, DueDate = due, Priority = priority, AssignedToId = c.UserId, RelatedProspectId = businessId,
        };
        db.Tasks.Add(task);
        var answer = JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(
            TaskOut(new TaskData(task.Id, title, note, task.Status, priority, due, businessId, business, null, null, task.UpdatedAt), DateTime.UtcNow), JsonOut))!;
        Audit(c, "add_task", "task", task.Id, title, business is null ? "added" : $"added about {business}", idem, answer);
        await db.SaveChangesAsync(ct);
        return answer;
    }

    private async Task<object> CompleteTask(Caller c, JsonObject a, CancellationToken ct)
    {
        Require(c.Tasks, "add or complete tasks");
        var id = GuidArg(a, "id") ?? throw new ToolProblem("Give the task's id from list_tasks.");
        var task = await VisibleTasks(c).FirstOrDefaultAsync(t => t.Id == id, ct)
                   ?? throw new ToolProblem("No task with that id: look it up with list_tasks.");
        if (task.Status != TaskStatus.Done)
        {
            await CheckDailyLimit(c, 1, ct);
            task.Status = TaskStatus.Done;
            task.UpdatedAt = DateTime.UtcNow;
            Audit(c, "complete_task", "task", task.Id, task.Title, "marked done");
            await db.SaveChangesAsync(ct);
        }
        return await OneTask(c, id, ct);
    }

    // ── get_today ─────────────────────────────────────────────────

    private async Task<object> GetToday(Caller c, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var localToday = IsraelTime.ToLocal(now).Date;
        var startUtc = IsraelTime.ToUtc(localToday) ?? now.Date;
        var endUtc = IsraelTime.ToUtc(localToday.AddDays(1)) ?? startUtc.AddDays(1);
        var agenda = await AgendaBuilder.BuildAsync(db, c.UserId, now, endUtc);

        // Businesses to write to today or earlier
        var followUps = await db.Prospects.AsNoTracking()
            .Where(p => p.NextContactAt != null && p.NextContactAt < endUtc && !p.DoNotContact
                        && p.Status != ProspectStatus.Won && p.Status != ProspectStatus.Lost)
            .OrderBy(p => p.NextContactAt).Take(MaxListed)
            .Select(p => new { id = p.Id, name = p.Name, city = p.City, status = p.Status.ToString(), score = p.Score, nextContactAt = p.NextContactAt })
            .ToListAsync(ct);
        var meetings = await db.ProspectMeetings.AsNoTracking()
            .Where(m => m.State == MeetingState.Scheduled && m.StartsAt >= startUtc && m.StartsAt < endUtc)
            .OrderBy(m => m.StartsAt)
            .Select(m => new { businessId = m.ProspectId, business = m.Prospect!.Name, startsAt = m.StartsAt, location = m.Location, goal = m.Goal })
            .ToListAsync(ct);
        var since = now.AddHours(-RecentAnswersHours);
        var answers = await db.ProspectContacts.AsNoTracking()
            .Where(x => x.OccurredAt >= since && !x.Automatic
                        && (x.Outcome == ContactOutcome.Replied || x.Outcome == ContactOutcome.Interested || x.Outcome == ContactOutcome.NotNow))
            .OrderByDescending(x => x.OccurredAt).Take(MaxListed)
            .Select(x => new { businessId = x.ProspectId, business = x.Prospect!.Name, when = x.OccurredAt, outcome = x.Outcome.ToString(), text = x.Text })
            .ToListAsync(ct);
        var inbox = await db.Notes.CountAsync(n => n.UserId == c.UserId && !n.IsArchived && n.ProspectId == null && n.Topic == null, ct);
        // Tasks about a business say which one
        var taskIds = agenda.Overdue.Concat(agenda.Today).Select(i => i.TaskId).OfType<Guid>().ToList();
        var businessOf = await db.Tasks.AsNoTracking().Where(t => taskIds.Contains(t.Id) && t.RelatedProspectId != null)
            .Select(t => new { t.Id, BusinessId = t.RelatedProspectId!.Value, Business = t.RelatedProspect!.Name })
            .ToDictionaryAsync(t => t.Id, ct);

        object Item(SmartCRM.Core.DTOs.Projects.AgendaItemDto i)
        {
            var b = i.TaskId is { } tid && businessOf.TryGetValue(tid, out var x) ? x : null;
            return new
            {
                kind = i.Kind == "Task" ? "task" : i.VacancyId is not null ? "job application" : "order reminder",
                title = i.Title, about = b?.Business ?? i.Subtitle, dueAt = i.Date, taskId = i.TaskId, orderId = i.ProjectId, vacancyId = i.VacancyId, businessId = b?.BusinessId,
            };
        }
        static object Order(SmartCRM.Core.DTOs.Projects.ProjectSummaryDto o) => new
        {
            id = o.Id, title = o.Title, status = o.Status, client = o.Lead?.Name, nextAction = o.NextAction,
            price = o.AgreedPrice, paid = o.PaidAmount, currency = o.Currency, dueDate = o.DueDate,
        };

        return new
        {
            date = localToday.ToString("yyyy-MM-dd"),
            timeZone = "Asia/Jerusalem",
            overdue = agenda.Overdue.Select(Item),
            dueToday = agenda.Today.Select(Item),
            followUpBusinesses = followUps.Select(f => new { f.id, f.name, f.city, f.status, f.score, f.nextContactAt, overdue = f.nextContactAt < startUtc }),
            meetingsToday = meetings,
            recentAnswers = answers.Select(x => new { x.businessId, x.business, x.when, x.outcome, text = x.text.Length <= 500 ? x.text : x.text[..500] + "…(cut)" }),
            ordersAwaitingReply = agenda.AwaitingReply.Select(Order),
            ordersAwaitingPayment = agenda.AwaitingPayment.Select(Order),
            inboxNotes = inbox,
            discussionsWithNewMessages = await NewFor(c).Select(m => m.DiscussionId).Distinct().CountAsync(ct),
        };
    }
}
